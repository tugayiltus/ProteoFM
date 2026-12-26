using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Work that another team does for a main work. Work has one main work at most.</summary>
public sealed class WorkOrderDependency : ITenantOwned
{
    public required Guid TenantId { get; init; }

    /// <summary>The dependent work.</summary>
    public required Guid WorkOrderId { get; init; }

    public required Guid MainWorkOrderId { get; init; }

    /// <summary>Both are in this facility.</summary>
    public required Guid FacilityId { get; init; }

    /// <summary>The main work cannot be delivered before this one is finished.</summary>
    public required bool IsRequired { get; init; }

    /// <summary>
    /// The dependent work was made for the main work and tells the same. False when it was there before and was only linked.
    /// </summary>
    public required bool IsOpened { get; init; }

    /// <summary>What the first team found.</summary>
    public required string Diagnosis { get; init; }

    /// <summary>Why another team has to do it.</summary>
    public required string Reason { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
