using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// Which rule decided about a request. The version never changes, so what the rule wants is read from there. The work order
/// carries no proposal, because the lists would show it to the proposed person before anybody agreed.
/// </summary>
public sealed class RequestRoute : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid RuleVersionId { get; init; }

    /// <summary>The rule inside the version.</summary>
    public required Guid RuleId { get; init; }
}
