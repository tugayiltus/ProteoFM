using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>Decides about the periods whose time has come. Whoever calls it holds the plan.</summary>
public sealed class MaintenanceSettlement(ProteoDbContext context, ScheduledWork work, EventRecorder events)
{
    internal const string Subject = "maintenance_plan";

    /// <summary>
    /// Makes the work of each period that is due. After a standstill only the latest one is made, and the others are
    /// recorded as missed. Suspends a plan whose asset or place is out of use.
    /// </summary>
    internal async Task SettleAsync(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (await work.FindPlaceAsync(plan.AssetId, cancellationToken) is not { } place)
        {
            plan.Suspend(now, null, null);
            events.Audit("maintenance_plan.suspended", Subject, plan.Id, null);
            return;
        }

        var schedule = revision.ToSchedule();
        var (due, added) = periods.TakeUntil(now.AddDays(revision.WarningDays), revision, schedule);
        context.AddRange(added);
        for (var index = 0; index < due.Count; index++)
        {
            var row = due[index];
            if (row.DueAt <= now && index < due.Count - 1)
            {
                row.State = MaintenanceOccurrenceState.Missed;
                continue;
            }

            var made = await work.MakeAsync(
                new WorkTemplate(
                    plan.TenantId, plan.AssetId, revision.CategoryId, revision.WorkTypeId, revision.Priority,
                    revision.Title, revision.Description, revision.EstimateMinutes, row.DueAt, revision.AssigneeId,
                    revision.TeamId, revision.DepartmentId, RecursFromId: null, revision.PublishedBy
                        ?? throw new InvalidOperationException("Only a published revision makes work."),
                    KeepsCategory: false, ProcedureId: revision.ProcedureId),
                place, cancellationToken);
            (row.State, row.WorkOrderId, row.RevisionId) = (MaintenanceOccurrenceState.Made, made.Id, revision.Id);
            events.Audit("work_order.planned", WorkOrder.Subject, made.Id, null, new { planId = plan.Id });
        }

        Await(plan, revision, periods);
    }

    /// <summary>Records the periods whose target passed while no work was made.</summary>
    internal void Close(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods, DateTimeOffset now)
    {
        var (due, added) = periods.TakeUntil(now, revision, revision.ToSchedule());
        context.AddRange(added);
        foreach (var row in due)
        {
            row.State = row.DueAt < plan.SuspendedAt
                ? MaintenanceOccurrenceState.Missed : MaintenanceOccurrenceState.Suspended;
        }
    }

    /// <summary>Tells the worker when it has to look at the plan again.</summary>
    internal static void Await(MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods) =>
        plan.NextAt = periods.NextTarget(revision.ToSchedule())?.AddDays(-revision.WarningDays);

    internal Task<MaintenancePlanRevision?> FindCurrentAsync(Guid planId, CancellationToken cancellationToken) =>
        context.CurrentRevisions().SingleOrDefaultAsync(row => row.PlanId == planId, cancellationToken);
}
