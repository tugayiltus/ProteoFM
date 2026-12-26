using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <param name="Version">The version of the plan that the person saw.</param>
/// <param name="DueOn">The new day in the time zone of the plan. In the next 366 days, and not after the end of the plan.</param>
/// <param name="LocalMinute">0 to 1439, the minute of that day.</param>
/// <param name="Reason">Why the period moves. It stays in the history.</param>
public sealed record MaintenanceReschedule(
    [property: JsonRequired] int Version, [property: JsonRequired] DateOnly DueOn, [property: JsonRequired] int LocalMinute,
    string Reason);

/// <summary>Moves one period of a plan. The later ones stay where they are.</summary>
public sealed class MaintenanceRescheduling(
    ProteoDbContext context, MaintenancePlanService plans, MaintenanceSettlement settlement,
    MaintenanceConflicts conflicts, Notifier notifier, EventRecorder events, TimeProvider clock)
{
    public Task<MaintenancePlanDetails> MoveAsync(
        ActiveSession active, Guid id, DateOnly periodOn, MaintenanceReschedule change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", change.Reason, Lengths.Reason);
        if (change.LocalMinute is < 0 or > Recurrence.LastMinute)
        {
            errors["localMinute"] = ["recurrence.local_minute"];
        }

        RejectedException.ThrowIfAny(errors);
        return plans.WriteAsync(active, id, change.Version, key, location, async (plan, scope, token) =>
        {
            if (plan.SuspendedAt is not null || await settlement.FindCurrentAsync(id, token) is not { } revision)
            {
                throw MaintenancePlanService.WrongState();
            }

            var now = clock.GetUtcNow();
            var schedule = revision.ToSchedule();
            var target = TargetOf(change, revision, schedule, now);
            var (row, periods) = await FindAsync(plan, revision, periodOn, active.UserId, token);
            var work = await FindWorkAsync(scope, active.UserId, row, token);
            MaintenanceConflicts.Refuse(
                await conflicts.FindAsync(plan, revision, periods, periodOn, target, work, active.UserId, token));
            var from = work?.DueAt ?? row.DueAt;
            if (work is not null)
            {
                await FollowAsync(work, target, active.UserId, token);
            }

            context.Add(new MaintenanceMove
            {
                Id = Guid.CreateVersion7(),
                TenantId = plan.TenantId,
                OccurrenceId = row.Id,
                FromDueAt = from,
                ToDueAt = target,
                Reason = change.Reason.Trim(),
                MovedBy = active.UserId,
                MovedAt = now,
            });
            row.DueAt = target;
            if (row.State is not MaintenanceOccurrenceState.Made)
            {
                row.State = MaintenanceOccurrenceState.Planned;
            }

            MaintenanceSettlement.Await(plan, revision, periods);
            events.Audit(
                "maintenance_plan.period_moved", MaintenanceSettlement.Subject, id, active.UserId,
                new { occurrenceId = row.Id });
        }, cancellationToken);
    }

    private static DateTimeOffset TargetOf(
        MaintenanceReschedule change, MaintenancePlanRevision revision, MaintenanceSchedule schedule, DateTimeOffset now)
    {
        var last = schedule.DayOf(now + MaintenanceConflicts.Reach);
        if (change.DueOn > last || change.DueOn > revision.EndsOn || change.DueOn < schedule.DayOf(now)
            || schedule.At(change.DueOn, change.LocalMinute) <= now)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["dueOn"] = ["maintenance.due_range"] });
        }

        return schedule.At(change.DueOn, change.LocalMinute);
    }

    /// <summary>Finds the record of a period, or starts one for a period that is still to come.</summary>
    private async Task<(MaintenanceOccurrence Row, MaintenancePeriods Periods)> FindAsync(
        MaintenancePlan plan, MaintenancePlanRevision revision, DateOnly periodOn, Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await context.OpenOccurrences().Where(row => row.PlanId == plan.Id).ToListAsync(cancellationToken);
        var row = await context.MaintenanceOccurrences
            .SingleOrDefaultAsync(found => found.PlanId == plan.Id && found.PeriodOn == periodOn, cancellationToken);
        await RequireTypeAsync(row, revision, userId, cancellationToken);
        if (row?.State is MaintenanceOccurrenceState.Withdrawn)
        {
            throw MaintenancePlanService.WrongState();
        }

        if (row is null)
        {
            var coming = new MaintenancePeriods(plan, rows).Coming(revision.ToSchedule())
                .TakeWhile(period => period.On <= periodOn).ToList();
            if (coming.Count == 0 || coming[^1].On != periodOn)
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            row = MaintenancePeriods.Record(coming[^1], revision);
            context.Add(row);
        }

        return (row, new MaintenancePeriods(plan, rows.Union([row])));
    }

    /// <summary>
    /// A period of a type that the person may not see is not there for them, like in the calendar. Its work can have another
    /// type than the plan, so the work decides once there is one.
    /// </summary>
    private async Task RequireTypeAsync(
        MaintenanceOccurrence? row, MaintenancePlanRevision revision, Guid userId, CancellationToken cancellationToken)
    {
        if (await context.ReadLimitsAsync(userId, cancellationToken) is not { } limits)
        {
            return;
        }

        var typeId = row switch
        {
            null => revision.WorkTypeId,
            { WorkOrderId: { } workId } => await context.WorkOrders.Where(work => work.Id == workId)
                .Select(work => work.WorkTypeId).SingleAsync(cancellationToken),
            _ => await context.MaintenancePlanRevisions.Where(used => used.Id == row.RevisionId)
                .Select(used => used.WorkTypeId).SingleAsync(cancellationToken),
        };
        if (!limits.Contains(typeId))
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }
    }

    /// <summary>Holds the work of a period. It stays at its site when the asset, and the plan with it, goes to another one.</summary>
    /// <returns>Null when there is none yet.</returns>
    private async Task<WorkOrder?> FindWorkAsync(
        AccessScope scope, Guid userId, MaintenanceOccurrence row, CancellationToken cancellationToken)
    {
        if (row.WorkOrderId is not { } workId)
        {
            return null;
        }

        await context.LockWorkOrderAsync(workId, cancellationToken);
        var work = await context.WorkOrders.SingleAsync(found => found.Id == workId, cancellationToken);
        if (!scope.Includes(work.FacilityId) || !await context.WorkOrders.Within(context, userId)
            .AnyAsync(found => found.Id == workId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }

        return work.Status is WorkOrderStatus.Closed or WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected
            ? throw MaintenancePlanService.WrongState() : work;
    }

    /// <summary>Moves the target of the work too, and tells the technician.</summary>
    private async Task FollowAsync(WorkOrder work, DateTimeOffset target, Guid userId, CancellationToken cancellationToken)
    {
        work.DueAt = target;
        await notifier.NotifyAssigneeAsync(work, NotificationKind.Rescheduled, userId, cancellationToken);
        events.Audit("work_order.rescheduled", WorkOrder.Subject, work.Id, userId);
        work.Version++;
    }
}
