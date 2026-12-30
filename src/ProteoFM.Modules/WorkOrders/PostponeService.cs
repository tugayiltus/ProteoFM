using System.Text.Json.Serialization;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Version">The version that the person saw.</param>
/// <param name="Until">When the work comes back.</param>
public sealed record WorkOrderPostponement(
    [property: JsonRequired] int Version, [property: JsonRequired] DateTimeOffset Until);

/// <summary>What the history keeps of a postponement, so that a later one does not take its dates away.</summary>
/// <param name="DueAt">The target at that moment. Empty when the work had none.</param>
/// <param name="Until">When the work goes on. Empty in the history from before both dates were kept.</param>
internal sealed record PostponedWork(DateTimeOffset? DueAt, DateTimeOffset? Until)
{
    public const string Action = "work_order.postponed";
}

/// <summary>Puts work that nobody has started aside until a later time.</summary>
public sealed class PostponeService(WorkOrderService workOrders, EventRecorder events, TimeProvider clock)
{
    public Task<WorkOrderDetails> PostponeAsync(
        ActiveSession active, Guid id, WorkOrderPostponement postponement, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(postponement);
        var errors = new Dictionary<string, string[]>();
        if (postponement.Until <= clock.GetUtcNow())
        {
            errors["until"] = ["work_order.postpone_past"];
        }

        RejectedException.ThrowIfAny(errors);
        return workOrders.ChangeAsync(
            active, id, postponement.Version, WorkOrderAction.Postpone, key, location, (row, _) =>
            {
                row.Status = WorkOrderStatus.Postponed;
                row.PostponedUntil = postponement.Until.ToUniversalTime();
                events.Audit(
                    PostponedWork.Action, WorkOrder.Subject, id, active.UserId,
                    new PostponedWork(row.DueAt, row.PostponedUntil));
                return Task.CompletedTask;
            }, cancellationToken);
    }
}
