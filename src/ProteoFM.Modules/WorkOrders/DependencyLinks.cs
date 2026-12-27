using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Writes the link between two works, for a person and for the worker.</summary>
public sealed class DependencyLinks(ProteoDbContext context, EventRecorder events, TimeProvider clock)
{
    /// <summary>Writes the link. The caller holds the main work and has checked both.</summary>
    internal void Add(
        WorkOrder main, Guid dependentId, bool isOpened, bool isRequired, string diagnosis, string reason, Guid userId)
    {
        context.Add(new WorkOrderDependency
        {
            TenantId = main.TenantId,
            WorkOrderId = dependentId,
            MainWorkOrderId = main.Id,
            FacilityId = main.FacilityId,
            IsRequired = isRequired,
            IsOpened = isOpened,
            Diagnosis = diagnosis.Trim(),
            Reason = reason.Trim(),
            CreatedBy = userId,
            CreatedAt = clock.GetUtcNow(),
        });
        events.Audit(
            "work_order.dependent_added", WorkOrder.Subject, main.Id, userId,
            new { DependentId = dependentId, IsRequired = isRequired });
    }
}
