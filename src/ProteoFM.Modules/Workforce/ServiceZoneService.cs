using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <param name="LocationId">Left out: the whole site. Otherwise the location with everything below it.</param>
public sealed record ZonePlace(Guid FacilityId, Guid? LocationId = null);

public sealed record NewServiceZone(string Name, IReadOnlyList<ZonePlace> Places);

public sealed record ServiceZoneChange(
    [property: JsonRequired] int Version, string Name, IReadOnlyList<ZonePlace> Places,
    [property: JsonRequired] bool IsActive);

/// <param name="Members">Who serves the zone.</param>
public sealed record ServiceZoneItem(
    Guid Id, string Name, bool IsActive, IReadOnlyList<ZonePlace> Places, IReadOnlyList<PersonItem> Members, int Version);

/// <summary>
/// Keeps the zones of the organization and the people who serve them. A planner sees a zone that touches one of their
/// sites, and changes it only when all its sites are theirs (ADR-0061).
/// </summary>
public sealed class ServiceZoneService(
    ProteoDbContext context, OrganizationAccess access, PersonDirectory people, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private const string Subject = "service_zone";
    private const int MostPlaces = 200;

    public Task<Page<ServiceZoneItem>> ListAsync(
        ActiveSession active, Guid? facilityId, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            if (facilityId is { } site)
            {
                WorkforceService.RequireScope(scope, site);
            }

            var isEverywhere = scope.IsWholeOrganization;
            var visible = scope.FacilityIds ?? [];
            var rows = context.ServiceZones.AsNoTracking()
                .Where(row => (isActive == null || row.IsActive == isActive)
                    && context.ServiceZonePlaces.Any(place => place.ServiceZoneId == row.Id
                        && (isEverywhere || visible.Contains(place.FacilityId))
                        && (facilityId == null || place.FacilityId == facilityId)));
            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ServiceZoneItem>(
                await DescribeAsync(found, active.Language, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ServiceZoneItem> CreateAsync(
        ActiveSession active, NewServiceZone request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var places = Validate(request.Name, request.Places);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await RequirePlacesAsync(scope, places, token);
            var zone = new ServiceZone
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(zone);
            AddPlaces(zone, places);
            events.Audit("service_zone.created", Subject, zone.Id, active.UserId);
            return await SaveAsync(active, zone, key, collection, token);
        }, cancellationToken);
    }

    public Task<ServiceZoneItem> ChangeAsync(
        ActiveSession active, Guid id, ServiceZoneChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var places = Validate(change.Name, change.Places);
        return WriteAsync(active, id, change.Version, key, collection, async (zone, present, scope, token) =>
        {
            var kept = present.Where(row => places.Contains(new ZonePlace(row.FacilityId, row.LocationId))).ToList();
            var added = places.Except(kept.Select(row => new ZonePlace(row.FacilityId, row.LocationId))).ToList();
            await RequirePlacesAsync(scope, added, token);
            context.RemoveRange(present.Except(kept));
            AddPlaces(zone, added);
            zone.Name = change.Name.Trim();
            zone.IsActive = change.IsActive;
            events.Audit("service_zone.updated", Subject, id, active.UserId);
        }, cancellationToken);
    }

    public Task<ServiceZoneItem> SetMembersAsync(
        ActiveSession active, Guid id, MemberSelection selection, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(selection);
        var wanted = selection.MemberIds?.ToHashSet() ?? throw FieldChecks.NotSupported("memberIds");
        return WriteAsync(active, id, selection.Version, key, collection, async (_, places, _, token) =>
        {
            var present = await context.ServiceZoneMembers.Where(row => row.ServiceZoneId == id).ToListAsync(token);
            var added = wanted.Except(present.Select(row => row.MembershipId)).ToArray();
            var removed = present.Where(row => !wanted.Contains(row.MembershipId)).ToArray();
            var sites = places.Select(row => row.FacilityId).Distinct().ToArray();
            if (await context.Memberships.CountAsync(
                member => added.Contains(member.Id) && member.IsActive && context.RoleAssignments.Any(grant =>
                    grant.MembershipId == member.Id && grant.Role == Role.Technician
                    && (grant.FacilityId == null || sites.Contains(grant.FacilityId.Value))), token) != added.Length)
            {
                throw FieldChecks.NotSupported("memberIds");
            }

            context.RemoveRange(removed);
            context.AddRange(added.Select(member => new ServiceZoneMember
            {
                TenantId = active.TenantId,
                ServiceZoneId = id,
                MembershipId = member,
            }));
            events.Audit(
                "service_zone.members_changed", Subject, id, active.UserId,
                new { Added = added, Removed = removed.Select(row => row.MembershipId) });
        }, cancellationToken);
    }

    private static List<ZonePlace> Validate(string? name, IReadOnlyList<ZonePlace>? places)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        if (places is null or { Count: 0 })
        {
            errors["places"] = ["required"];
        }
        else if (places.Count > MostPlaces || places.Contains(null!))
        {
            errors["places"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return [.. places!.Distinct()];
    }

    /// <summary>Every place has to exist in its site, and every site has to belong to the rights of the person.</summary>
    private async Task RequirePlacesAsync(
        AccessScope scope, List<ZonePlace> places, CancellationToken cancellationToken)
    {
        foreach (var facilityId in places.Select(place => place.FacilityId).Distinct())
        {
            await ShiftService.RequireFacilityAsync(context, scope, facilityId, cancellationToken);
        }

        var ids = places.Select(place => place.LocationId).OfType<Guid>().Distinct().ToArray();
        var sites = await context.Locations.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.FacilityId, cancellationToken);
        if (places.Exists(place => place.LocationId is { } id
            && (!sites.TryGetValue(id, out var facilityId) || facilityId != place.FacilityId)))
        {
            throw FieldChecks.NotSupported("places");
        }
    }

    private void AddPlaces(ServiceZone zone, IEnumerable<ZonePlace> places) =>
        context.AddRange(places.Select(place => new ServiceZonePlace
        {
            Id = Guid.CreateVersion7(),
            TenantId = zone.TenantId,
            ServiceZoneId = zone.Id,
            FacilityId = place.FacilityId,
            LocationId = place.LocationId,
        }));

    private Task<ServiceZoneItem> WriteAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        Func<ServiceZone, List<ServiceZonePlace>, AccessScope, CancellationToken, Task> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var zone = await context.ServiceZones.SingleOrDefaultAsync(row => row.Id == id, token);
            var places = await context.ServiceZonePlaces.Where(row => row.ServiceZoneId == id).ToListAsync(token);
            if (zone is null || !places.Exists(place => scope.Includes(place.FacilityId)))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            places.ForEach(place => WorkforceService.RequireScope(scope, place.FacilityId));
            if (zone.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(zone, places, scope, token);
            zone.Version++;
            return await SaveAsync(active, zone, key, collection, token);
        }, cancellationToken);

    private async Task<ServiceZoneItem> SaveAsync(
        ActiveSession active, ServiceZone zone, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        idempotency.Complete(key, $"{collection}/{zone.Id}");
        await context.SaveOrRejectAsync("schedule.zone_name_taken", cancellationToken);
        return (await DescribeAsync([zone], active.Language, cancellationToken))[0];
    }

    private async Task<IReadOnlyList<ServiceZoneItem>> DescribeAsync(
        List<ServiceZone> rows, string language, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var places = (await context.ServiceZonePlaces.AsNoTracking().Where(row => ids.Contains(row.ServiceZoneId))
            .OrderBy(row => row.Id).ToListAsync(cancellationToken))
            .ToLookup(row => row.ServiceZoneId, row => new ZonePlace(row.FacilityId, row.LocationId));
        var members = await context.ServiceZoneMembers.AsNoTracking().Where(row => ids.Contains(row.ServiceZoneId))
            .ToListAsync(cancellationToken);
        var names = await people.ReadSortedAsync(
            [.. members.Select(row => row.MembershipId).Distinct()], language, cancellationToken);
        var zones = members.ToLookup(row => row.ServiceZoneId, row => row.MembershipId);
        return [.. rows.Select(row => new ServiceZoneItem(
            row.Id, row.Name, row.IsActive, [.. places[row.Id]],
            [.. names.Where(person => zones[row.Id].Contains(person.Id))], row.Version))];
    }
}
