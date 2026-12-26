using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>What two plans need at the same time.</summary>
public enum MaintenanceConflictKind
{
    Asset,
    Assignee,
    Team,
}

/// <param name="Kind">What both need.</param>
/// <param name="PlanId">The other plan. It can be in a site that the person does not see, then the title is empty.</param>
/// <param name="Title">The title of the other plan.</param>
/// <param name="DueAt">When the maintenance of this plan starts.</param>
/// <param name="OtherDueAt">When the maintenance of the other plan starts.</param>
/// <param name="OtherEndsAt">When it ends.</param>
public sealed record MaintenanceConflict(
    MaintenanceConflictKind Kind, Guid? PlanId, string? Title, DateTimeOffset DueAt, DateTimeOffset OtherDueAt,
    DateTimeOffset OtherEndsAt);

/// <summary>The time that one maintenance takes, from its target to the end of its duration.</summary>
/// <param name="PeriodOn">The period it belongs to.</param>
/// <param name="Start">The target.</param>
/// <param name="End">The target plus the duration.</param>
public sealed record MaintenanceWindow(DateOnly PeriodOn, DateTimeOffset Start, DateTimeOffset End);

/// <summary>
/// Finds plans that need the same asset, person or team at the same time. It looks one year ahead. Whoever acts on the
/// result holds the organization, so that two plans cannot be published at the same moment.
/// </summary>
public sealed class MaintenanceConflicts(ProteoDbContext context, TimeProvider clock)
{
    internal static readonly TimeSpan Reach = TimeSpan.FromDays(366);
    private const int Most = 20;

    /// <summary>The conflicts of all coming periods of a revision.</summary>
    internal Task<IReadOnlyList<MaintenanceConflict>> FindAsync(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return FindAsync(plan, revision, WindowsOf(revision, revision.ToSchedule(), periods, now), now, cancellationToken);
    }

    /// <summary>The conflicts of one moved period, also with the other periods of its own plan.</summary>
    internal async Task<IReadOnlyList<MaintenanceConflict>> FindAsync(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods, MaintenanceWindow moved,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var made = (await OpenWork([plan.Id]).ToListAsync(cancellationToken))
            .Select(row => WindowOf(row.PeriodOn, row.DueAt, revision));
        List<MaintenanceWindow> own =
        [
            .. WindowsOf(revision, revision.ToSchedule(), periods, now).Concat(made)
                .Where(window => window.PeriodOn != moved.PeriodOn).OrderBy(window => window.Start),
        ];
        return
        [
            .. Overlaps([moved], own).Select(pair => new MaintenanceConflict(
                MaintenanceConflictKind.Asset, plan.Id, revision.Title, moved.Start, pair.Other.Start, pair.Other.End)),
            .. await FindAsync(plan, revision, [moved], now, cancellationToken),
        ];
    }

    /// <summary>Joins the pairs of two sorted lists. All windows of one plan are equally long, so their ends are sorted too.</summary>
    public static IEnumerable<(MaintenanceWindow One, MaintenanceWindow Other)> Overlaps(
        IReadOnlyList<MaintenanceWindow> ones, IReadOnlyList<MaintenanceWindow> others)
    {
        ArgumentNullException.ThrowIfNull(ones);
        ArgumentNullException.ThrowIfNull(others);
        var first = 0;
        foreach (var one in ones)
        {
            while (first < others.Count && others[first].End <= one.Start)
            {
                first++;
            }

            for (var index = first; index < others.Count && others[index].Start < one.End; index++)
            {
                yield return (one, others[index]);
            }
        }
    }

    internal static MaintenanceWindow WindowOf(DateOnly periodOn, DateTimeOffset due, MaintenancePlanRevision revision) =>
        new(periodOn, due, due.AddMinutes(revision.EstimateMinutes));

    private static List<MaintenanceWindow> WindowsOf(
        MaintenancePlanRevision revision, MaintenanceSchedule schedule, MaintenancePeriods periods, DateTimeOffset now) =>
    [
        .. periods.Coming(schedule).TakeWhile(period => period.At < now + Reach)
            .Select(period => WindowOf(period.On, period.At, revision))
            .Concat(periods.Moved.Select(row => WindowOf(row.PeriodOn, row.DueAt, revision)))
            .Where(window => window.End > now).OrderBy(window => window.Start),
    ];

    private async Task<IReadOnlyList<MaintenanceConflict>> FindAsync(
        MaintenancePlan plan, MaintenancePlanRevision revision, IReadOnlyList<MaintenanceWindow> windows,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var others = await context.MaintenancePlans.AsNoTracking()
            .Where(other => other.Id != plan.Id && other.SuspendedAt == null)
            .Join(
                context.CurrentRevisions().AsNoTracking(), other => other.Id, current => current.PlanId,
                (other, current) => new { Plan = other, Revision = current })
            .Where(pair => pair.Plan.AssetId == plan.AssetId
                || (revision.AssigneeId != null && pair.Revision.AssigneeId == revision.AssigneeId)
                || (revision.TeamId != null && pair.Revision.TeamId == revision.TeamId))
            .OrderBy(pair => pair.Plan.Id).ToListAsync(cancellationToken);
        var ids = others.Select(pair => pair.Plan.Id).ToList();
        var rows = (await context.OpenOccurrences().AsNoTracking().Where(row => ids.Contains(row.PlanId))
            .ToListAsync(cancellationToken)).ToLookup(row => row.PlanId);
        var made = (await OpenWork(ids).ToListAsync(cancellationToken)).ToLookup(row => row.PlanId);
        var found = new List<MaintenanceConflict>();
        foreach (var other in others)
        {
            var taken = made[other.Plan.Id].Select(row => WindowOf(row.PeriodOn, row.DueAt, other.Revision));
            List<MaintenanceWindow> reserved =
            [
                .. WindowsOf(
                    other.Revision, other.Revision.ToSchedule(), new(other.Plan, rows[other.Plan.Id]), now)
                    .Concat(taken).OrderBy(window => window.Start),
            ];
            found.AddRange(Overlaps(windows, reserved).Take(Most).Select(pair => new MaintenanceConflict(
                KindOf(plan, revision, other.Plan, other.Revision), other.Plan.Id, other.Revision.Title, pair.One.Start,
                pair.Other.Start, pair.Other.End)));
        }

        return [.. found.OrderBy(row => row.DueAt).ThenBy(row => row.PlanId).Take(Most)];
    }

    private static MaintenanceConflictKind KindOf(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePlan other, MaintenancePlanRevision current) =>
        plan.AssetId == other.AssetId ? MaintenanceConflictKind.Asset
        : revision.AssigneeId is not null && revision.AssigneeId == current.AssigneeId ? MaintenanceConflictKind.Assignee
        : MaintenanceConflictKind.Team;

    /// <summary>Work that is made already still needs its time.</summary>
    private IQueryable<OpenWindow> OpenWork(IReadOnlyCollection<Guid> planIds) =>
        from row in context.MaintenanceOccurrences
        join work in context.WorkOrders on row.WorkOrderId equals work.Id
        where planIds.Contains(row.PlanId) && work.Status != WorkOrderStatus.Closed
            && work.Status != WorkOrderStatus.Cancelled && work.Status != WorkOrderStatus.Rejected
        select new OpenWindow(row.PlanId, row.PeriodOn, work.DueAt ?? row.DueAt);

    internal static void Refuse(IReadOnlyList<MaintenanceConflict> conflicts)
    {
        if (conflicts.Count > 0)
        {
            throw new RejectedException(RejectionKind.Conflict, "maintenance.conflict");
        }
    }

    private sealed record OpenWindow(Guid PlanId, DateOnly PeriodOn, DateTimeOffset DueAt);
}
