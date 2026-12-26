using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

/// <summary>
/// The exception of a planner: one condition of one work order does not stop its stage. It never counts for the planner who
/// gave it.
/// </summary>
public sealed class FieldRuleRelease : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>The version that the condition belongs to.</summary>
    public required Guid FieldRuleVersionId { get; init; }

    public required Guid ConditionId { get; init; }

    public required string Reason { get; init; }

    public required Guid GrantedBy { get; init; }

    public required DateTimeOffset GrantedAt { get; init; }
}
