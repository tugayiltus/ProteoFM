using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

/// <summary>
/// A final measurement was outside its limits, so somebody has to look again. There is one for each condition of a work
/// order, whatever is measured later.
/// </summary>
public sealed class ThresholdFollowUp : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid ConditionId { get; init; }

    /// <summary>The first measurement outside the limits.</summary>
    public required Guid ProofId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
