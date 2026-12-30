using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>Somebody who could do the work.</summary>
public sealed record Deputy(Guid Id, string Name);

/// <summary>Planned maintenance that has no work order yet.</summary>
/// <param name="PeriodOn">Names the period of the plan.</param>
public sealed record LeaveMaintenance(
    Guid PlanId, DateOnly PeriodOn, string Title, WorkPriority Priority, Guid FacilityId);

/// <summary>Work that the leave gets in the way of.</summary>
/// <param name="BookingId">Left out when the work has no time yet.</param>
/// <param name="Work">
/// Null for coming maintenance, and when the planner may not see or plan the work. The time is taken all the same.
/// </param>
/// <param name="Maintenance">
/// Set for coming maintenance that the planner sees. Without a booking, a work and a maintenance, it is maintenance of
/// another site.
/// </param>
/// <param name="AssigneeId">Who has the work. Null for work that nobody has and that only this person can do.</param>
/// <param name="IsCritical">True when nobody else can do it.</param>
/// <param name="Deputies">The first people who could do it.</param>
/// <param name="DeputyCount">How many could do it.</param>
public sealed record LeaveConflict(
    Guid? BookingId, int? BookingVersion, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, DateTimeOffset? DueAt,
    CapacityWork? Work, LeaveMaintenance? Maintenance, Guid? AssigneeId, bool IsCritical, IReadOnlyList<Deputy> Deputies, int DeputyCount);

/// <param name="Total">All conflicts, also those that are left out of the list.</param>
/// <param name="Critical">How many of all conflicts are critical.</param>
/// <param name="IsComplete">False when there is so much coming maintenance that only the most urgent and the first periods were read.</param>
/// <param name="Conflicts">The critical ones first, then by time.</param>
public sealed record LeaveImpact(
    LeaveItem Leave, int Total, int Critical, bool IsComplete, IReadOnlyList<LeaveConflict> Conflicts);

/// <summary>Shows what a leave means for the work (ADR-0061). It changes nothing.</summary>
public sealed class LeaveImpactReader(
    ProteoDbContext context, WorkOrderReader reader, MaintenanceCalendar calendar, DeputyFinder deputies,
    PersonDirectory people, TimeProvider clock)
{
    private const int MostConflicts = 200;
    private const int MostDeputies = 5;

    /// <summary>How many coming periods are read, and get a look for deputies.</summary>
    private const int MostPeriods = 2_000;

    internal async Task<LeaveImpact> ReadAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, LeaveItem leave, TimeSlot period,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)!;
        // What has ended is not in the way any more.
        var open = period with { StartsAt = period.StartsAt > now ? period.StartsAt : now };
        var coming = open.StartsAt < open.EndsAt
            ? await calendar.ReadComingAsync(
                scope, active.UserId, leave.MembershipId, open.StartsAt, open.EndsAt, MostPeriods, cancellationToken)
            : new ComingPeriods([], true);
        List<Conflict> found =
        [
            .. await FindWorkAsync(active, grants, scope, leave.MembershipId, period, open, cancellationToken),
            .. await FindMaintenanceAsync([.. coming.Rows], leave.MembershipId, cancellationToken),
        ];
        var shown = found.OrderByDescending(row => row.IsCritical)
            .ThenBy(row => row.Booking?.StartsAt ?? row.Work?.DueAt ?? row.Maintenance?.DueAt)
            .ThenBy(row => row.Work?.Id ?? row.Maintenance?.PlanId).Take(MostConflicts).ToList();
        var names = (await people.ReadAsync(
            [.. shown.SelectMany(row => row.Deputies.Take(MostDeputies)).Distinct()], cancellationToken))
            .ToDictionary(row => row.Id, row => row.Name);
        return new LeaveImpact(
            leave, found.Count, found.Count(row => row.IsCritical), coming.IsComplete,
            [.. shown.Select(row => new LeaveConflict(
                row.Booking?.Id, row.Booking?.Version, row.Booking?.StartsAt, row.Booking?.EndsAt,
                row.Work?.DueAt ?? row.Maintenance?.DueAt, row.Work is { } work ? CapacityWork.Of(work) : null,
                row.Maintenance is { IsVisible: true } plan
                    ? new LeaveMaintenance(plan.PlanId, plan.PeriodOn, plan.Title, plan.Priority, plan.FacilityId)
                    : null,
                row.Booking?.MembershipId ?? row.Work?.AssigneeId ?? row.Maintenance?.AssigneeId, row.IsCritical,
                [.. row.Deputies.Take(MostDeputies).Select(id => new Deputy(id, names[id]))], row.Deputies.Count))]);
    }

    private async Task<List<Conflict>> FindMaintenanceAsync(
        List<ComingMaintenance> coming, Guid membershipId, CancellationToken cancellationToken)
    {
        var visible = coming.FindAll(row => row.IsVisible);
        var covers = await deputies.FindAsync(
            visible.ConvertAll(row => new CoverNeed(row, DeputyFinder.DueTimeOf(row), false)), membershipId,
            cancellationToken);
        return
        [
            .. visible.Select((row, index) => (Row: row, Cover: covers[index]))
                .Where(row => row.Row.AssigneeId is not null || row.Cover is { IsAble: true, Deputies.Count: 0 })
                .Select(row => new Conflict(
                    null, null, row.Row, row.Cover.Deputies, row.Cover.Deputies.Count == 0)),
            .. coming.Where(row => !row.IsVisible).Select(row => new Conflict(null, null, row, [], false)),
        ];
    }

    /// <param name="open">The part of the leave that is still to come.</param>
    private async Task<List<Conflict>> FindWorkAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, AccessScope scope, Guid membershipId, TimeSlot period,
        TimeSlot open, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var isEverywhere = scope.IsWholeOrganization;
        var sites = scope.FacilityIds ?? [];
        var visible = reader.Visible(grants, active.UserId).AsNoTracking()
            .Where(row => isEverywhere || sites.Contains(row.FacilityId));
        var bookings = await context.Bookings.AsNoTracking()
            .Where(row => row.MembershipId == membershipId && row.ReleasedAt == null
                && row.EndsAt > open.StartsAt && row.StartsAt < period.EndsAt)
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

        List<Conflict> met = [
            .. bookings.Where(row => works.ContainsKey(row.WorkOrderId))
                .Select(row => new Conflict(row, works[row.WorkOrderId], null, [], false)),
            .. unbooked.Select(row => new Conflict(null, row, null, [], false))];
        var covers = await deputies.FindAsync(
            [.. met.Select(row => row.Booking is { } booking
                ? new CoverNeed(row.Work!, new TimeSlot(booking.StartsAt, booking.EndsAt), true)
                : new CoverNeed(row.Work!, DeputyFinder.DueTimeOf(row.Work!, now), false))],
            membershipId, cancellationToken);
        return [
            .. met.Select((row, index) => (Conflict: row with
            {
                Deputies = covers[index].Deputies,
                IsCritical = covers[index].Deputies.Count == 0,
            }, covers[index].IsAble))
                // Work that nobody has is a matter of this leave only when it needs exactly this person.
                .Where(row => row.Conflict.Work!.AssigneeId is not null || (row.IsAble && row.Conflict.IsCritical))
                .Select(row => row.Conflict),
            .. bookings.Where(row => !works.ContainsKey(row.WorkOrderId))
                .Select(row => new Conflict(row, null, null, [], false))];
    }

    private sealed record Conflict(
        Booking? Booking, WorkOrder? Work, ComingMaintenance? Maintenance, IReadOnlyList<Guid> Deputies, bool IsCritical);
}
