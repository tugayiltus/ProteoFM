using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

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
}

/// <summary>The only place that knows which states and which dates belong to a figure.</summary>
public sealed class WorkMeasures(ProteoDbContext context, TimeProvider clock)
{
    private const string WorkCancelled = "work_order.cancelled";
    private const string RequestCancelled = "request.cancelled";

    private static readonly WorkOrderStatus[] OpenStates =
    [
        WorkOrderStatus.Open, WorkOrderStatus.Assigned, WorkOrderStatus.Viewed, WorkOrderStatus.InProgress,
        WorkOrderStatus.OnHold, WorkOrderStatus.Postponed, WorkOrderStatus.PendingReview,
    ];

    /// <summary>
    /// Leaves the work that a figure counts. With a period, only work that was there on at least one of its days, and
    /// for completed and cancelled work only what ended on one of them.
    /// </summary>
    internal async Task<IQueryable<WorkOrder>> ApplyAsync(
        IQueryable<WorkOrder> rows, WorkMeasure? measure, WorkPeriod? period, CancellationToken cancellationToken)
    {
        var open = rows.Where(row => OpenStates.Contains(row.Status));
        var counted = measure switch
        {
            null => rows,
            WorkMeasure.Open => open,
            WorkMeasure.Unassigned => open.Where(row => row.AssigneeId == null),
            WorkMeasure.Overdue => Overdue(open),
            WorkMeasure.DueToday => await DueTodayAsync(open, cancellationToken),
            WorkMeasure.WaitingForApproval => rows.Where(row => row.Status == WorkOrderStatus.PendingApproval),
            WorkMeasure.Completed => rows.Where(row => row.Status == WorkOrderStatus.Closed),
            WorkMeasure.Cancelled => rows.Where(row => row.Status == WorkOrderStatus.Cancelled),
            _ => throw new ArgumentOutOfRangeException(nameof(measure), measure, null),
        };
        return period is null ? counted : await DuringAsync(counted, measure, period, cancellationToken);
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

    /// <summary>When work was cancelled. The state and its audit event are written in one transaction.</summary>
    internal IQueryable<Cancellation> Cancellations() => context.AuditEvents
        .Where(row => row.SubjectType == WorkOrder.Subject
            && (row.Action == WorkCancelled || row.Action == RequestCancelled))
        .GroupBy(row => row.SubjectId)
        .Select(rows => new Cancellation { WorkOrderId = rows.Key, At = rows.Max(row => row.OccurredAt) });

    /// <summary>The date that a planner has set goes before the target of the policy.</summary>
    internal IQueryable<DueWork> WithDue(IQueryable<WorkOrder> rows) => rows.Select(row => new DueWork
    {
        Work = row,
        DueAt = row.DueAt ?? context.SlaPeriods.Where(period => period.WorkOrderId == row.Id)
            .OrderByDescending(period => period.StartedAt).ThenByDescending(period => period.Id)
            .Select(period => period.ResolutionDueAt).FirstOrDefault(),
    });

    /// <summary>A target that stands still is not missed. It moves when the clock goes on.</summary>
    private IQueryable<WorkOrder> Overdue(IQueryable<WorkOrder> open)
    {
        var now = clock.GetUtcNow();
        return open.Where(row => row.DueAt < now
            || (row.DueAt == null && context.SlaPeriods.Where(period => period.WorkOrderId == row.Id)
                .OrderByDescending(period => period.StartedAt).ThenByDescending(period => period.Id)
                .Select(period => (bool?)(period.ResolutionDueAt < (period.PausedAt ?? now)))
                .FirstOrDefault() == true));
    }

    private async Task<IQueryable<WorkOrder>> DueTodayAsync(
        IQueryable<WorkOrder> open, CancellationToken cancellationToken)
    {
        var windows = await WindowsAsync(WorkPeriod.Today, cancellationToken);
        return from row in WithDue(open)
               join window in windows on row.Work.FacilityId equals window.FacilityId
               where row.DueAt >= window.StartAt && row.DueAt < window.EndAt
               select row.Work;
    }

    private async Task<IQueryable<WorkOrder>> DuringAsync(
        IQueryable<WorkOrder> rows, WorkMeasure? measure, WorkPeriod period, CancellationToken cancellationToken)
    {
        var windows = await WindowsAsync(period, cancellationToken);
        var isCompleted = measure is WorkMeasure.Completed;
        var isCancelled = measure is WorkMeasure.Cancelled;
        return from row in rows
               join window in windows on row.FacilityId equals window.FacilityId
               join cancellation in Cancellations() on row.Id equals cancellation.WorkOrderId into ends
               from end in ends.DefaultIfEmpty()
               where row.Status != WorkOrderStatus.Rejected && row.CreatedAt < window.EndAt
                   && (row.Status != WorkOrderStatus.Closed || row.ClosedAt >= window.StartAt)
                   && (row.Status != WorkOrderStatus.Cancelled || end!.At >= window.StartAt)
                   && (!isCompleted || row.ClosedAt < window.EndAt)
                   && (!isCancelled || end!.At < window.EndAt)
               select row;
    }
}

/// <summary>The days of a period at one facility, from the first moment to the first one after it.</summary>
internal sealed record FacilityWindow(Guid FacilityId, DateTimeOffset StartAt, DateTimeOffset EndAt);

internal sealed class Cancellation
{
    public required Guid WorkOrderId { get; init; }

    public required DateTimeOffset At { get; init; }
}

internal sealed class DueWork
{
    public required WorkOrder Work { get; init; }

    public required DateTimeOffset? DueAt { get; init; }
}
