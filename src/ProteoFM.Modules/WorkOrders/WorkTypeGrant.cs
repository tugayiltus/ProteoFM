using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// Limits a member to a work type. A member without one sees every type that the roles allow. It never gives a right
/// (ADR-0054).
/// </summary>
public sealed class WorkTypeGrant : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    public required Guid WorkTypeId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
