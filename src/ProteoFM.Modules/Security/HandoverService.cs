using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Security;

/// <summary>
/// Gives the open incidents of a facility from one shift to the next. The receiver names every incident that is open, so none
/// goes over unseen, and none is left behind.
/// </summary>
public sealed class HandoverService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    IncidentReader incidents, SecurityPeople people, PlaceRules places, TimeProvider clock)
{
    /// <summary>The latest first.</summary>
    public Task<Page<HandoverItem>> ListAsync(
        ActiveSession active, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.HandleIncidents, async (scope, token) =>
        {
            var rows = Within(scope).AsNoTracking().Where(row => facilityId == null || row.FacilityId == facilityId);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<HandoverItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<HandoverDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await Within(grants.Require(Permission.HandleIncidents)).AsNoTracking()
                .SingleOrDefaultAsync(one => one.Id == id, token) ?? throw SecurityRefusals.NotFound();
            return await DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Offers the shift to the next person. Nothing changes hands yet.</summary>
    /// <param name="collection">The address of the handovers.</param>
    public Task<HandoverDetails> OfferAsync(
        ActiveSession active, NewHandover request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("shift", request.Shift, Lengths.Name);
        errors.CheckOptionalText("note", request.Note, Lengths.Comment);
        if (request.ToUserId == active.UserId)
        {
            errors["toUserId"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            if (!grants.Require(Permission.HandleIncidents).Includes(request.FacilityId))
            {
                throw SecurityRefusals.Wrong("facilityId");
            }

            await places.FindAsync(request.FacilityId, locationId: null, assetId: null, token);
            if (!await people.HandlesIncidentsAsync(request.ToUserId, request.FacilityId, token))
            {
                throw SecurityRefusals.Wrong("toUserId");
            }

            var row = new SecurityHandover
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                Shift = request.Shift.Trim(),
                FromUserId = active.UserId,
                ToUserId = request.ToUserId,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("security.handover_offered", SecurityHandover.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync(SecurityRefusals.HandoverOpen, token);
            return await DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Takes over every open incident of the facility. The receiver has to name exactly those.</summary>
    public Task<HandoverDetails> AcceptAsync(
        ActiveSession active, Guid id, HandoverAcceptance acceptance, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(acceptance);
        if (acceptance.IncidentIds is null)
        {
            throw SecurityRefusals.Wrong("incidentIds");
        }

        return ChangeAsync(active, id, key, location, async (row, _, now, token) =>
        {
            if (row.ToUserId != active.UserId)
            {
                throw SecurityRefusals.Forbidden();
            }

            await context.LockOpenIncidentsAsync(row.FacilityId, token);
            var open = await context.SecurityIncidents
                .Where(incident => incident.FacilityId == row.FacilityId && incident.State != IncidentState.Closed)
                .ToListAsync(token);
            if (!open.Select(incident => incident.Id).ToHashSet().SetEquals(acceptance.IncidentIds))
            {
                throw SecurityRefusals.HandoverChanged();
            }

            foreach (var incident in open)
            {
                incident.HolderId = active.UserId;
                incident.Version++;
                context.Add(new SecurityHandoverIncident
                {
                    TenantId = row.TenantId,
                    HandoverId = row.Id,
                    IncidentId = incident.Id,
                    FacilityId = row.FacilityId,
                });
                context.Add(new SecurityIncidentEntry
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = row.TenantId,
                    IncidentId = incident.Id,
                    Kind = IncidentEntryKind.HandedOver,
                    CreatedBy = active.UserId,
                    CreatedAt = now,
                });
            }

            row.AcceptedAt = now;
            events.Audit("security.handover_accepted", SecurityHandover.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Takes a handover back that nobody accepted, for example when the wrong person was chosen.</summary>
    public Task<HandoverDetails> WithdrawAsync(
        ActiveSession active, Guid id, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return ChangeAsync(active, id, key, location, (row, grants, now, _) =>
        {
            if (row.FromUserId != active.UserId && !grants.Supervises(row.FacilityId))
            {
                throw SecurityRefusals.Forbidden();
            }

            row.WithdrawnAt = now;
            events.Audit("security.handover_withdrawn", SecurityHandover.Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    private Task<HandoverDetails> ChangeAsync(
        ActiveSession active, Guid id, WriteKey? key, string location,
        Func<SecurityHandover, List<AccessGrant>, DateTimeOffset, CancellationToken, Task> change,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = grants.Require(Permission.HandleIncidents);
            await context.LockHandoverAsync(id, token);
            var row = await Within(scope).SingleOrDefaultAsync(one => one.Id == id, token)
                ?? throw SecurityRefusals.NotFound();
            if (StateOf(row) != HandoverState.Waiting)
            {
                throw SecurityRefusals.HandoverOver();
            }

            await change(row, grants, clock.GetUtcNow(), token);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);

    private IQueryable<SecurityHandover> Within(AccessScope scope)
    {
        var allowed = scope.FacilityIds;
        return context.SecurityHandovers.Where(row => allowed == null || allowed.Contains(row.FacilityId));
    }

    private static HandoverState StateOf(SecurityHandover row) =>
        row.AcceptedAt is not null ? HandoverState.Accepted
        : row.WithdrawnAt is not null ? HandoverState.Withdrawn : HandoverState.Waiting;

    private async Task<HandoverDetails> DescribeAsync(
        SecurityHandover row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var isWaiting = StateOf(row) == HandoverState.Waiting;
        var item = (await ToItemsAsync([row], cancellationToken)).Single();
        var seen = isWaiting
            ? context.SecurityIncidents.Where(
                incident => incident.FacilityId == row.FacilityId && incident.State != IncidentState.Closed)
            : context.SecurityIncidents.Where(incident => context.SecurityHandoverIncidents.Any(
                one => one.HandoverId == row.Id && one.IncidentId == incident.Id));
        var found = await seen.AsNoTracking().OrderByDescending(incident => incident.Severity == IncidentSeverity.Critical)
            .ThenBy(incident => incident.ReportedAt).ThenBy(incident => incident.Id).ToListAsync(cancellationToken);
        return new HandoverDetails(
            row.Id, item, row.Note, await incidents.ToItemsAsync(found, cancellationToken),
            isWaiting && row.ToUserId == userId,
            isWaiting && (row.FromUserId == userId || grants.Supervises(row.FacilityId)));
    }

    private async Task<List<HandoverItem>> ToItemsAsync(List<SecurityHandover> rows, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var facilityIds = rows.Select(row => row.FacilityId).Distinct().ToList();
        var facilities = await context.Facilities.Where(row => facilityIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Name, row.TimeZone }).ToDictionaryAsync(row => row.Id, cancellationToken);
        var userIds = rows.Select(row => row.FromUserId).Concat(rows.Select(row => row.ToUserId)).Distinct().ToList();
        var names = await context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        var accepted = await context.SecurityHandoverIncidents.Where(row => ids.Contains(row.HandoverId))
            .GroupBy(row => row.HandoverId).Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var open = await context.SecurityIncidents
            .Where(row => facilityIds.Contains(row.FacilityId) && row.State != IncidentState.Closed)
            .GroupBy(row => row.FacilityId).Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        return rows.ConvertAll(row =>
        {
            var state = StateOf(row);
            return new HandoverItem(
                row.Id, row.FacilityId, facilities[row.FacilityId].Name, facilities[row.FacilityId].TimeZone, row.Shift,
                names.GetValueOrDefault(row.FromUserId), names.GetValueOrDefault(row.ToUserId), state, row.CreatedAt,
                row.AcceptedAt,
                state == HandoverState.Waiting
                    ? open.GetValueOrDefault(row.FacilityId)
                    : accepted.GetValueOrDefault(row.Id));
        });
    }
}
