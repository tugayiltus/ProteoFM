using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What a figure counts. The parts of open work may overlap, so they are never added up.</summary>
public enum WorkMeasure
{
    Open,
    Unassigned,
    Overdue,
    DueToday,
    WaitingForApproval,
    Completed,
    Cancelled,

    /// <summary>Open work whose due date is on a day of the period.</summary>
    Due,

    /// <summary>What was closed on the present day of its site or on the six days before it.</summary>
    CompletedLastSevenDays,
}

/// <summary>The only place that knows which states and which dates belong to a figure.</summary>
public sealed class WorkMeasures(ProteoDbContext context, TimeProvider clock)
{
    private const string WorkCancelled = "work_order.cancelled";

    private static readonly WorkOrderStatus[] OpenStates =
    [
        WorkOrderStatus.Open, WorkOrderStatus.Assigned, WorkOrderStatus.Viewed, WorkOrderStatus.InProgress,
        WorkOrderStatus.OnHold, WorkOrderStatus.Postponed, WorkOrderStatus.PendingReview,
    ];

    internal static bool IsOpen(WorkOrderStatus status) => OpenStates.Contains(status);

    /// <summary>
    /// Leaves the work that a figure counts. With a period, only work that was there on at least one of its days, and
    /// for completed and cancelled work only what ended on one of them. Without both, nothing is left out.
    /// </summary>
    internal async Task<IQueryable<WorkOrder>> ApplyAsync(
        IQueryable<WorkOrder> rows, WorkMeasure? measure, WorkPeriod? period, CancellationToken cancellationToken)
    {
        if (measure is null && period is null)
        {
            return rows;
        }

        var work = Worked(rows);
        var open = work.Where(row => OpenStates.Contains(row.Status));
        var counted = measure switch
        {
            null => work,
            WorkMeasure.Open => open,
            WorkMeasure.Unassigned => open.Where(row => row.AssigneeId == null),
            WorkMeasure.Overdue => Overdue(open),
            WorkMeasure.DueToday => await DueDuringAsync(open, WorkPeriod.Today, cancellationToken),
            WorkMeasure.WaitingForApproval => rows.Where(row => row.Status == WorkOrderStatus.PendingApproval),
            WorkMeasure.Completed => work.Where(row => row.Status == WorkOrderStatus.Closed),
            WorkMeasure.CompletedLastSevenDays => await DuringAsync(
                work.Where(row => row.Status == WorkOrderStatus.Closed), measure, WorkPeriod.LastWeek, cancellationToken),
            WorkMeasure.Cancelled => work.Where(row => row.Status == WorkOrderStatus.Cancelled),
            WorkMeasure.Due => await DueDuringAsync(open, period ?? WorkPeriod.Always, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(measure), measure, null),
        };
        return period is null || measure is WorkMeasure.Due ? counted : await DuringAsync(counted, measure, period, cancellationToken);
    }

    /// <summary>
    /// A request that was rejected, or withdrawn before anybody approved it, never was work. Neither is a sample.
    /// </summary>
    internal static IQueryable<WorkOrder> Worked(IQueryable<WorkOrder> rows) => rows.Where(row =>
        row.SampleSetId == null && row.Status != WorkOrderStatus.Rejected
        && (row.Status != WorkOrderStatus.Cancelled || !row.IsRequest || row.DecidedAt != null));

    /// <summary>
    /// The requests that were rejected, with a period only those of its days. They never were work, so no figure of the
    /// work holds them.
    /// </summary>
    internal async Task<IQueryable<WorkOrder>> RejectedAsync(
        IQueryable<WorkOrder> rows, WorkPeriod? period, CancellationToken cancellationToken)
    {
        var rejected = rows.Where(row => row.SampleSetId == null && row.Status == WorkOrderStatus.Rejected);
        if (period is null)
        {
            return rejected;
        }

        var windows = await WindowsAsync(period, cancellationToken);
        return from row in rejected
               join window in windows on row.FacilityId equals window.FacilityId
               where row.DecidedAt >= window.StartAt && row.DecidedAt < window.EndAt
               select row;
    }

    /// <summary>The first moment of a period and the first one after it, for each facility.</summary>
    internal async Task<IQueryable<FacilityWindow>> WindowsAsync(
        WorkPeriod period, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var zones = await context.Facilities.Select(row => new { row.Id, row.TimeZone }).ToListAsync(cancellationToken);
        var windows = zones.Select(row => period.In(row.TimeZone, now)).ToList();
        var ids = zones.Select(row => row.Id).ToArray();
        var starts = windows.Select(window => window.Start).ToArray();
        var ends = windows.Select(window => window.End).ToArray();
        return context.Database.SqlQuery<FacilityWindow>(
            $"""
            SELECT facility_id, start_at, end_at
            FROM unnest({ids}, {starts}, {ends}) AS facility_window (facility_id, start_at, end_at)
            """);
    }

    /// <summary>
    /// When work was cancelled. The state and its audit event are written in one transaction, and the state is final, so
    /// there is one event. The action stands in the condition of an index.
    /// </summary>
    internal IQueryable<AuditEvent> Cancellations() => context.AuditEvents.Where(row => row.Action == WorkCancelled);

    /// <summary>The date that a planner has set goes before the target of the policy.</summary>
    internal IQueryable<DueWork> WithDue(IQueryable<WorkOrder> rows) => rows.Select(row => new DueWork
    {
        Work = row,
        DueAt = row.DueAt ?? context.SlaPeriods.Where(period => period.WorkOrderId == row.Id)
            .OrderByDescending(period => period.StartedAt).ThenByDescending(period => period.Id)
            .Select(period => period.ResolutionDueAt).FirstOrDefault(),
        StoppedAt = row.DueAt != null ? null : context.SlaPeriods.Where(period => period.WorkOrderId == row.Id)
            .OrderByDescending(period => period.StartedAt).ThenByDescending(period => period.Id)
            .Select(period => period.PausedAt).FirstOrDefault(),
    });

    /// <summary>
    /// The one rule for late work, in the dashboard, the report, the lists and the jobs of a person. Work that waits for
    /// a review is still open, so it is late once its target has passed. A target that stands still is not missed. It
    /// moves when the clock goes on.
    /// </summary>
    private IQueryable<WorkOrder> Overdue(IQueryable<WorkOrder> open)
    {
        var now = clock.GetUtcNow();
        return open.Where(row => row.DueAt < now
            || (row.DueAt == null && context.SlaPeriods.Where(period => period.WorkOrderId == row.Id)
                .OrderByDescending(period => period.StartedAt).ThenByDescending(period => period.Id)
                .Select(period => (bool?)(period.ResolutionDueAt < (period.PausedAt ?? now)))
                .FirstOrDefault() == true));
    }

    private async Task<IQueryable<WorkOrder>> DueDuringAsync(
        IQueryable<WorkOrder> open, WorkPeriod period, CancellationToken cancellationToken)
    {
        var windows = await WindowsAsync(period, cancellationToken);
        return from row in WithDue(open)
               join window in windows on row.Work.FacilityId equals window.FacilityId
               where row.DueAt >= window.StartAt && row.DueAt < window.EndAt
               select row.Work;
    }

    private async Task<IQueryable<WorkOrder>> DuringAsync(
        IQueryable<WorkOrder> rows, WorkMeasure? measure, WorkPeriod period, CancellationToken cancellationToken)
    {
        var windows = await WindowsAsync(period, cancellationToken);
        var cancellations = Cancellations();
        var placed = from row in rows
                     join window in windows on row.FacilityId equals window.FacilityId
                     where row.CreatedAt < window.EndAt
                     select new { Work = row, window.StartAt, window.EndAt };
        placed = measure switch
        {
            null => placed.Where(row =>
                (row.Work.Status != WorkOrderStatus.Closed || row.Work.ClosedAt >= row.StartAt)
                && (row.Work.Status != WorkOrderStatus.Cancelled || cancellations.Any(end =>
                    end.SubjectId == row.Work.Id && end.OccurredAt >= row.StartAt))),
            WorkMeasure.Completed or WorkMeasure.CompletedLastSevenDays => placed.Where(row =>
                row.Work.ClosedAt >= row.StartAt && row.Work.ClosedAt < row.EndAt),
            WorkMeasure.Cancelled => placed.Where(row => cancellations.Any(end =>
                end.SubjectId == row.Work.Id && end.OccurredAt >= row.StartAt && end.OccurredAt < row.EndAt)),
            _ => placed,
        };
        return placed.Select(row => row.Work);
    }
}

/// <summary>The days of a period at one facility, from the first moment to the first one after it.</summary>
internal sealed record FacilityWindow(Guid FacilityId, DateTimeOffset StartAt, DateTimeOffset EndAt);

internal sealed class DueWork
{
    public required WorkOrder Work { get; init; }

    public required DateTimeOffset? DueAt { get; init; }

    /// <summary>Since when the clock of the policy stands still. A date that a planner has set goes on.</summary>
    public required DateTimeOffset? StoppedAt { get; init; }
}
