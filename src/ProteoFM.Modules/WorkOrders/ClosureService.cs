using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Compliance;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Sends work back: a delivery that is not good enough, or closed work that has to go on.</summary>
/// <param name="Version">The version that the person saw.</param>
/// <param name="Reason">What is missing. The person who does the work reads it.</param>
public sealed record WorkOrderReturn([property: JsonRequired] int Version, string Reason);

/// <summary>Decides about delivered work. Nobody decides about work in which they had a part.</summary>
public sealed class ClosureService(
    WorkOrderService workOrders, WorkOrderReader reader, AssignmentRules rules, ComplianceRecorder records,
    EventRecorder events, SlaClock slaClock, Notifier notifier, LastControls lastControls, StockLedger stock,
    PermitGate permits, TimeProvider clock)
{
    public Task<WorkOrderDetails> CloseAsync(
        ActiveSession active, Guid id, WorkOrderStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        return ReviewAsync(active, id, step.Version, WorkOrderAction.Close, key, location, async (row, token) =>
        {
            row.Status = WorkOrderStatus.Closed;
            row.ClosedAt = clock.GetUtcNow();
            Record(row, "work_order.closed", "asset.work_closed", active.UserId);
            await stock.ReleaseForWorkAsync(id, active.UserId, token);
            await notifier.NotifyAssigneeAsync(row, NotificationKind.Closed, active.UserId, token);
        }, cancellationToken, (row, grants, token) => records.RecordAsync(row, grants, active.UserId, token));
    }

    /// <summary>The work goes on. What was delivered stays, and no timer starts by itself.</summary>
    public Task<WorkOrderDetails> ReturnAsync(
        ActiveSession active, Guid id, WorkOrderReturn request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        var reason = ReasonOf(request);
        return ReviewAsync(active, id, request.Version, WorkOrderAction.Return, key, location, async (row, token) =>
        {
            // Nobody has the work when its person lost the access to a sensitive category while it waited.
            // Work that needs a permit waits for the next start, because the old permit was handed back.
            row.Status = row.AssigneeId is null ? WorkOrderStatus.Open
                : await permits.HasGapAsync(row, userId: null, token) ? WorkOrderStatus.Assigned
                : WorkOrderStatus.InProgress;
            row.ReviewNote = reason;
            row.RoundStartedAt = clock.GetUtcNow();
            await lastControls.CancelForWorkAsync(row, reason, active.UserId, token);
            events.Audit("work_order.returned", WorkOrder.Subject, id, active.UserId);
            await notifier.NotifyAssigneeAsync(row, NotificationKind.Returned, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The work goes back to its person, or waits for one when that person can no longer do it.</summary>
    public Task<WorkOrderDetails> ReopenAsync(
        ActiveSession active, Guid id, WorkOrderReturn request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        var reason = ReasonOf(request);
        return ReviewAsync(active, id, request.Version, WorkOrderAction.Reopen, key, location, async (row, token) =>
        {
            AssignmentRecord? move = null;
            if (!await rules.TechniciansFor(row).AnyAsync(member => member.Id == row.AssigneeId, token))
            {
                move = new AssignmentRecord(row.AssigneeId, null);
                row.AssigneeId = null;
            }

            row.Status = WorkOrderRules.StatusFor(row.AssigneeId);
            row.ReviewNote = reason;
            row.RoundStartedAt = clock.GetUtcNow();
            row.ClosedAt = null;
            await slaClock.StartAsync(row, isReopened: true, token);
            await lastControls.CancelForWorkAsync(row, reason, active.UserId, token);
            Record(row, "work_order.reopened", "asset.work_reopened", active.UserId, move);
            await notifier.NotifyAssigneeAsync(row, NotificationKind.Reopened, active.UserId, token);
        }, cancellationToken);
    }

    private static string ReasonOf(WorkOrderReturn request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return request.Reason.Trim();
    }

    private Task<WorkOrderDetails> ReviewAsync(
        ActiveSession active, Guid id, int version, WorkOrderAction action, WriteKey? key, string location,
        Func<WorkOrder, CancellationToken, Task> change, CancellationToken cancellationToken,
        Func<WorkOrder, IReadOnlyCollection<AccessGrant>, CancellationToken, Task>? record = null) =>
        workOrders.ChangeAsync(active, id, version, action, key, location, async (row, token) =>
        {
            if (!await reader.MayReviewAsync(row, active.UserId, token))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            await change(row, token);
        }, cancellationToken, record);

    /// <summary>The end of work belongs to the life of the asset too.</summary>
    private void Record(WorkOrder row, string action, string assetAction, Guid userId, AssignmentRecord? move = null)
    {
        events.Audit(action, WorkOrder.Subject, row.Id, userId, move);
        if (row.AssetId is { } assetId)
        {
            events.Audit(assetAction, AssetReader.Subject, assetId, userId, new { workOrderId = row.Id });
        }
    }
}
