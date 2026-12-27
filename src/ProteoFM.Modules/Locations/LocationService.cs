using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Locations;

/// <param name="Kind">Cannot change later.</param>
/// <param name="ParentId">Required for everything but a facility.</param>
/// <param name="Code">Unique in the facility.</param>
/// <param name="Name">What people call the place.</param>
/// <param name="TimeZone">Required for a facility, and not allowed for anything else.</param>
public sealed record NewLocation(
    [property: JsonRequired] LocationKind Kind, Guid? ParentId, string Code, string Name, string? TimeZone);

/// <param name="ParentId">Where the copy goes. Required for everything but a facility.</param>
/// <param name="Code">Of the copied location itself. The codes below it follow from it.</param>
/// <param name="Name">Of the copied location itself. Everything below keeps its name.</param>
public sealed record LocationCopy(Guid? ParentId, string Code, string Name);

public sealed record LocationChange(Guid? ParentId, string Code, string Name, string? TimeZone, int Version);

/// <summary>Changes the location tree. Writes in one facility wait for each other, so the tree stays a tree.</summary>
public sealed class LocationService(
    ProteoDbContext context, OrganizationAccess access, LocationReader reader, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private const string CodeTaken = "location.code_taken";

    /// <param name="active">The signed-in person.</param>
    /// <param name="request">The new location.</param>
    /// <param name="key">Makes a repeat harmless, or null.</param>
    /// <param name="collection">Where locations can be read.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    public Task<LocationDetails> CreateAsync(
        ActiveSession active, NewLocation request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Kind, request.ParentId, request.Code, request.Name, request.TimeZone);
        return access.ExecuteAsync(active, Permission.ManageLocations, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var id = Guid.CreateVersion7();
            if (request.ParentId is { } parentId)
            {
                var parent = await LockAsync(scope, parentId, token);
                Add(active, id, parent, request);
            }
            else
            {
                RequireWholeOrganization(scope);
                context.Add(new Facility
                {
                    Id = id,
                    TenantId = active.TenantId,
                    Code = request.Code.Trim(),
                    Name = request.Name.Trim(),
                    TimeZone = request.TimeZone!,
                    CreatedAt = clock.GetUtcNow(),
                });
            }

            RecordCreation(active, id, request);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return await reader.DescribeAsync(await reader.FindAsync(scope, id, token), token);
        }, cancellationToken);
    }

    /// <summary>
    /// Adds locations below one facility with the rules of a single one, inside the work of the caller, who also saves.
    /// A parent that is new as well stands before its children.
    /// </summary>
    internal async Task AddAsync(
        ActiveSession active, Guid facilityId, IReadOnlyList<(Guid Id, NewLocation Input)> items,
        CancellationToken cancellationToken)
    {
        var scope = await access.LockAsync(active, Permission.ManageLocations, cancellationToken);
        var facility = await LockAsync(scope, facilityId, cancellationToken);
        var parentIds = items.Select(item => item.Input.ParentId).Distinct().ToArray();
        var nodes = await context.LocationNodes.AsNoTracking()
            .Where(row => row.FacilityId == facility.Id && parentIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        foreach (var (id, input) in items)
        {
            RejectedException.ThrowIfAny(Check(input));
            if (input.ParentId is not { } parentId || !nodes.TryGetValue(parentId, out var parent))
            {
                throw FieldChecks.NotSupported("parentId");
            }

            nodes[id] = Add(active, id, parent, input);
            RecordCreation(active, id, input);
        }
    }

    /// <summary>The fields that nobody can store, whatever else is in the organization.</summary>
    internal static Dictionary<string, string[]> Check(NewLocation input) =>
        Check(input.Kind, input.ParentId, input.Code, input.Name, input.TimeZone);

    /// <summary>Why a location cannot stand below another one, or null when it can.</summary>
    internal static string? FindParentProblem(LocationKind parent, bool isParentActive, LocationKind child) =>
        !LocationRules.CanContain(parent, child) ? "location.parent_kind" : isParentActive ? null : "location.inactive";

    /// <summary>
    /// Copies a location and everything below it. A place that is inactive stays inactive in the copy. Labels, assets,
    /// files, work and history stay with the source. A copy may stand below its own source.
    /// </summary>
    /// <returns>The top of the copy.</returns>
    public Task<LocationDetails> CopyAsync(
        ActiveSession active, Guid sourceId, LocationCopy request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return access.ExecuteAsync(active, Permission.ManageLocations, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var source = await reader.FindAsync(scope, sourceId, token);
            Validate(source.Kind, request.ParentId, request.Code, request.Name, source.TimeZone);
            var parent = request.ParentId is { } parentId ? await reader.FindAsync(scope, parentId, token) : null;
            await LockFacilitiesAsync([source.FacilityId, parent?.FacilityId ?? source.FacilityId], token);
            source = await reader.FindAsync(scope, sourceId, token);
            var below = await (await reader.Below(source, token)).AsNoTracking().OrderBy(row => row.Id).ToListAsync(token);
            var top = new CopiedTop(Guid.CreateVersion7(), request.Code.Trim(), request.Name.Trim());
            if (parent is null)
            {
                RequireWholeOrganization(scope);
                context.Add(new Facility
                {
                    Id = top.Id,
                    TenantId = active.TenantId,
                    Code = top.Code,
                    Name = top.Name,
                    TimeZone = source.TimeZone!,
                    IsActive = source.IsActive,
                    CreatedAt = clock.GetUtcNow(),
                });
                AddCopies(active, top, source, below, top.Id, [top.Code]);
            }
            else
            {
                parent = await reader.FindAsync(scope, parent.Id, token);
                RequireParent(parent, source.Kind);
                var taken = await context.Locations.Where(row => row.FacilityId == parent.FacilityId)
                    .Select(row => row.Code).ToListAsync(token);
                context.Add(new Location
                {
                    Id = top.Id,
                    TenantId = active.TenantId,
                    FacilityId = parent.FacilityId,
                    ParentId = ParentKey(parent),
                    Kind = source.Kind,
                    Code = top.Code,
                    Name = top.Name,
                    IsActive = source.IsActive,
                    CreatedAt = clock.GetUtcNow(),
                });
                AddCopies(active, top, source, below, parent.FacilityId, [.. taken, top.Code]);
            }

            events.Audit(
                "location.copied", LocationReader.Subject, top.Id, active.UserId,
                new { SourceId = source.Id, request.ParentId, Others = below.Count });
            idempotency.Complete(key, $"{collection}/{top.Id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return await reader.DescribeAsync(await reader.FindAsync(scope, top.Id, token), token);
        }, cancellationToken);
    }

    /// <summary>Changes the names, or moves a location inside its facility.</summary>
    public Task<LocationDetails> UpdateAsync(
        ActiveSession active, Guid id, LocationChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return access.ExecuteAsync(active, Permission.ManageLocations, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var node = await LockAsync(scope, id, token);
            RequireVersion(node, change.Version);
            Validate(node.Kind, change.ParentId, change.Code, change.Name, change.TimeZone);
            if (node.Kind == LocationKind.Facility)
            {
                var facility = await context.Facilities.SingleAsync(row => row.Id == id, token);
                facility.Code = change.Code.Trim();
                facility.Name = change.Name.Trim();
                facility.TimeZone = change.TimeZone!;
                facility.Version++;
            }
            else
            {
                var location = await context.Locations.SingleAsync(row => row.Id == id, token);
                if (change.ParentId is { } parentId && parentId != node.ParentId)
                {
                    location.ParentId = ParentKey(await FindNewParentAsync(scope, node, parentId, token));
                }

                location.Code = change.Code.Trim();
                location.Name = change.Name.Trim();
                location.Version++;
            }

            events.Audit(
                "location.updated", LocationReader.Subject, id, active.UserId,
                new { OldParentId = node.ParentId, change.ParentId, Version = node.Version + 1 });
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return await reader.DescribeAsync(await reader.FindAsync(scope, id, token), token);
        }, cancellationToken);
    }

    /// <summary>Deactivates everything below too. Activation does not, because it cannot know what was active.</summary>
    public Task<LocationDetails> SetActiveAsync(
        ActiveSession active, Guid id, bool isActive, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageLocations, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var node = await LockAsync(scope, id, token);
            if (node.Kind == LocationKind.Facility)
            {
                RequireWholeOrganization(scope);
            }

            RequireVersion(node, version);
            if (node.IsActive != isActive)
            {
                var others = 0;
                if (isActive)
                {
                    await RequireActiveParentAsync(scope, node, token);
                }
                else
                {
                    var below = await reader.Below(node, token);
                    others = await below.Where(row => row.IsActive).ExecuteUpdateAsync(
                        row => row.SetProperty(item => item.IsActive, false)
                            .SetProperty(item => item.Version, item => item.Version + 1),
                        token);
                }

                await StoreActiveAsync(node, isActive, token);
                events.Audit(
                    isActive ? "location.activated" : "location.deactivated", LocationReader.Subject, id, active.UserId,
                    new { Others = others });
            }

            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync(CodeTaken, token);
            return await reader.DescribeAsync(await reader.FindAsync(scope, id, token), token);
        }, cancellationToken);
    }

    private static Guid? ParentKey(LocationNode parent) =>
        parent.Kind == LocationKind.Facility ? null : parent.Id;

    private static void RequireVersion(LocationNode node, int version)
    {
        if (node.Version != version)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }

    private static void RequireWholeOrganization(AccessScope scope)
    {
        if (!scope.IsWholeOrganization)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private static void RequireParent(LocationNode parent, LocationKind child)
    {
        if (!LocationRules.CanContain(parent.Kind, child))
        {
            throw new RejectedException(RejectionKind.Invalid, "location.parent_kind");
        }

        if (!parent.IsActive)
        {
            throw new RejectedException(RejectionKind.Conflict, "location.inactive");
        }
    }

    private static void Validate(LocationKind kind, Guid? parentId, string? code, string? name, string? timeZone) =>
        RejectedException.ThrowIfAny(Check(kind, parentId, code, name, timeZone));

    private static Dictionary<string, string[]> Check(
        LocationKind kind, Guid? parentId, string? code, string? name, string? timeZone)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Enum.IsDefined(kind))
        {
            errors["kind"] = ["not_supported"];
        }

        var isFacility = kind == LocationKind.Facility;
        if (isFacility != parentId is null)
        {
            errors["parentId"] = [isFacility ? "not_supported" : "required"];
        }

        errors.CheckText("code", code, Lengths.Code);
        errors.CheckText("name", name, Lengths.Name);
        if (isFacility ? timeZone is null || !TimeZoneNames.IsSupported(timeZone) : timeZone is not null)
        {
            errors["timeZone"] = ["not_supported"];
        }

        return errors;
    }

    /// <returns>The new location as a parent for others.</returns>
    private LocationNode Add(ActiveSession active, Guid id, LocationNode parent, NewLocation request)
    {
        RequireParent(parent, request.Kind);
        var location = new Location
        {
            Id = id,
            TenantId = active.TenantId,
            FacilityId = parent.FacilityId,
            ParentId = ParentKey(parent),
            Kind = request.Kind,
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(location);
        return new LocationNode
        {
            Id = id,
            TenantId = location.TenantId,
            FacilityId = location.FacilityId,
            ParentId = parent.Id,
            Kind = location.Kind,
            Code = location.Code,
            Name = location.Name,
            IsActive = location.IsActive,
            Version = location.Version,
        };
    }

    /// <param name="active">The signed-in person.</param>
    /// <param name="top">The top of the copy.</param>
    /// <param name="source">The location that is copied.</param>
    /// <param name="below">Everything below the source.</param>
    /// <param name="facilityId">Where the copy stands.</param>
    /// <param name="taken">The codes in that facility. Those of the copy are added.</param>
    private void AddCopies(
        ActiveSession active, CopiedTop top, LocationNode source, List<Location> below, Guid facilityId,
        HashSet<string> taken)
    {
        var copies = below.ToDictionary(row => row.Id, _ => Guid.CreateVersion7());
        copies[source.Id] = top.Id;
        foreach (var row in below)
        {
            var id = copies[row.Id];
            var code = LocationCodes.ForCopy(row.Code, source.Code, top.Code, Lengths.Code, taken);
            context.Add(new Location
            {
                Id = id,
                TenantId = active.TenantId,
                FacilityId = facilityId,
                ParentId = row.ParentId is { } parentId ? copies[parentId] : null,
                Kind = row.Kind,
                Code = code,
                Name = row.Name,
                IsActive = row.IsActive,
                CreatedAt = clock.GetUtcNow(),
            });
            events.Audit(
                "location.created", LocationReader.Subject, id, active.UserId,
                new { row.Kind, ParentId = copies[row.ParentId ?? source.Id], SourceId = row.Id });
        }
    }

    private void RecordCreation(ActiveSession active, Guid id, NewLocation request) =>
        events.Audit("location.created", LocationReader.Subject, id, active.UserId, new { request.Kind, request.ParentId });

    private async Task<LocationNode> FindNewParentAsync(
        AccessScope scope, LocationNode node, Guid parentId, CancellationToken cancellationToken)
    {
        var parent = await reader.FindAsync(scope, parentId, cancellationToken);
        if (parent.FacilityId != node.FacilityId)
        {
            throw new RejectedException(RejectionKind.Invalid, "location.facility_fixed");
        }

        var below = await reader.Below(node, cancellationToken);
        if (parent.Id == node.Id || await below.AnyAsync(row => row.Id == parentId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "location.cycle");
        }

        RequireParent(parent, node.Kind);
        return parent;
    }

    private async Task RequireActiveParentAsync(
        AccessScope scope, LocationNode node, CancellationToken cancellationToken)
    {
        if (node.ParentId is { } parentId)
        {
            RequireParent(await reader.FindAsync(scope, parentId, cancellationToken), node.Kind);
        }
    }

    private async Task StoreActiveAsync(LocationNode node, bool isActive, CancellationToken cancellationToken)
    {
        if (node.Kind == LocationKind.Facility)
        {
            var facility = await context.Facilities.SingleAsync(row => row.Id == node.Id, cancellationToken);
            facility.IsActive = isActive;
            facility.Version++;
        }
        else
        {
            var location = await context.Locations.SingleAsync(row => row.Id == node.Id, cancellationToken);
            location.IsActive = isActive;
            location.Version++;
        }
    }

    /// <summary>Always in the same order, so two copies between the same facilities do not block each other.</summary>
    private async Task LockFacilitiesAsync(Guid[] ids, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.facilities WHERE id = ANY ({ids}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    /// <summary>Locks the facility, then reads again what an earlier writer may have changed.</summary>
    private async Task<LocationNode> LockAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var node = await reader.FindAsync(scope, id, cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.facilities WHERE id = {node.FacilityId} FOR NO KEY UPDATE", cancellationToken);
        return await reader.FindAsync(scope, id, cancellationToken);
    }

    private sealed record CopiedTop(Guid Id, string Code, string Name);
}
