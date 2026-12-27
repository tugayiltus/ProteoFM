using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>Somebody who could do the work.</summary>
public sealed record Deputy(Guid Id, string Name);

/// <summary>Work that the leave gets in the way of.</summary>
/// <param name="BookingId">Left out when the work has no time yet.</param>
/// <param name="Work">Null when the planner may not see or plan it. The time is taken all the same.</param>
/// <param name="AssigneeId">Who has the work. Null for work that nobody has and that only this person can do.</param>
/// <param name="IsCritical">True when nobody else can do it.</param>
/// <param name="Deputies">The first people who could do it.</param>
/// <param name="DeputyCount">How many could do it.</param>
public sealed record LeaveConflict(
    Guid? BookingId, int? BookingVersion, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, DateTimeOffset? DueAt,
    CapacityWork? Work, Guid? AssigneeId, bool IsCritical, IReadOnlyList<Deputy> Deputies, int DeputyCount);

/// <param name="Total">All conflicts, also those that are left out of the list.</param>
/// <param name="Critical">How many of all conflicts are critical.</param>
/// <param name="Conflicts">The critical ones first, then by time.</param>
public sealed record LeaveImpact(LeaveItem Leave, int Total, int Critical, IReadOnlyList<LeaveConflict> Conflicts);

/// <summary>Shows what a leave means for the work (ADR-0061). It changes nothing.</summary>
public sealed class LeaveImpactReader(
    ProteoDbContext context, WorkOrderReader reader, DeputyFinder deputies, PersonDirectory people, TimeProvider clock)
{
    private const int MostConflicts = 200;
    private const int MostDeputies = 5;

    internal async Task<LeaveImpact> ReadAsync(
        ActiveSession active, IReadOnlyCollection<Grant> grants, LeaveItem leave, TimeSlot period,
        CancellationToken cancellationToken)
    {
        var found = await FindAsync(active, grants, leave.MembershipId, period, cancellationToken);
        var shown = found.OrderByDescending(row => row.IsCritical)
            .ThenBy(row => row.Booking?.StartsAt ?? row.Work!.DueAt).ThenBy(row => row.Work?.Id).Take(MostConflicts).ToList();
        var names = (await people.ReadAsync(
            [.. shown.SelectMany(row => row.Deputies.Take(MostDeputies)).Distinct()], cancellationToken))
            .ToDictionary(row => row.Id, row => row.Name);
        return new LeaveImpact(
            leave, found.Count, found.Count(row => row.IsCritical),
            [.. shown.Select(row => new LeaveConflict(
                row.Booking?.Id, row.Booking?.Version, row.Booking?.StartsAt, row.Booking?.EndsAt, row.Work?.DueAt,
                row.Work is { } work ? CapacityWork.Of(work) : null,
                row.Booking?.MembershipId ?? row.Work?.AssigneeId, row.IsCritical,
                [.. row.Deputies.Take(MostDeputies).Select(id => new Deputy(id, names[id]))], row.Deputies.Count))]);
    }

    private async Task<List<Conflict>> FindAsync(
        ActiveSession active, IReadOnlyCollection<Grant> grants, Guid membershipId, TimeSlot period,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)!;
        var isEverywhere = scope.IsWholeOrganization;
        var sites = scope.FacilityIds ?? [];
        var visible = reader.Visible(grants, active.UserId).AsNoTracking()
            .Where(row => isEverywhere || sites.Contains(row.FacilityId));
        // What has ended is not in the way any more.
        var begin = period.StartsAt > now ? period.StartsAt : now;
        var bookings = await context.Bookings.AsNoTracking()
            .Where(row => row.MembershipId == membershipId && row.ReleasedAt == null
                && row.EndsAt > begin && row.StartsAt < period.EndsAt)
            .ToListAsync(cancellationToken);
        var bookedIds = bookings.ConvertAll(row => row.WorkOrderId);
        var works = await visible.Where(row => bookedIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        // Work that is late counts as due now.
        var unbooked = await visible.Where(row => row.SampleSetId == null
                && ((row.AssigneeId == null && row.Status == WorkOrderStatus.Open)
                    || (row.AssigneeId == membershipId
                        && (row.Status == WorkOrderStatus.Assigned || row.Status == WorkOrderStatus.Viewed
                            || row.Status == WorkOrderStatus.InProgress || row.Status == WorkOrderStatus.OnHold)))
                && !context.Bookings.Any(booking => booking.WorkOrderId == row.Id && booking.ReleasedAt == null)
                && row.DueAt < period.EndsAt && (row.DueAt >= period.StartsAt || period.StartsAt <= now))
            .ToListAsync(cancellationToken);

        List<Conflict> open = [
            .. bookings.Where(row => works.ContainsKey(row.WorkOrderId))
                .Select(row => new Conflict(row, works[row.WorkOrderId], [], false)),
            .. unbooked.Select(row => new Conflict(null, row, [], false))];
        var covers = await deputies.FindAsync(
            [.. open.Select(row => row.Booking is { } booking
                ? new CoverNeed(row.Work!, new TimeSlot(booking.StartsAt, booking.EndsAt), true)
                : new CoverNeed(row.Work!, DeputyFinder.DueTimeOf(row.Work!, now), false))],
            membershipId, cancellationToken);
        return [
            .. open.Select((row, index) => (Conflict: row with
            {
                Deputies = covers[index].Deputies,
                IsCritical = covers[index].Deputies.Count == 0,
            }, covers[index].IsAble))
                // Work that nobody has is a matter of this leave only when it needs exactly this person.
                .Where(row => row.Conflict.Work!.AssigneeId is not null || (row.IsAble && row.Conflict.IsCritical))
                .Select(row => row.Conflict),
            .. bookings.Where(row => !works.ContainsKey(row.WorkOrderId))
                .Select(row => new Conflict(row, null, [], false))];
    }

    private sealed record Conflict(Booking? Booking, WorkOrder? Work, IReadOnlyList<Guid> Deputies, bool IsCritical);
}
