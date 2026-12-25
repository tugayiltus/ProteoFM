using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Fills the form of new work. Work that was made with it keeps its own values.</summary>
public sealed class WorkOrderTemplate : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    public required string Title { get; set; }

    public required string Description { get; set; }

    public required Guid WorkTypeId { get; set; }

    public required WorkPriority Priority { get; set; }

    public int? EstimateMinutes { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
