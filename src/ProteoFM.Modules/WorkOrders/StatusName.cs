using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// What an organization calls a state in one language. It is only a text: rules, clocks, reports and exports know the state
/// alone (ADR-0065).
/// </summary>
public sealed class StatusName : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required WorkOrderStatus Status { get; init; }

    public required string Language { get; init; }

    public required string Name { get; init; }
}
