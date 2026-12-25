using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>The last number that an organization gave in a year.</summary>
public sealed class WorkOrderCounter : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required int Year { get; init; }

    public required int Last { get; init; }
}
