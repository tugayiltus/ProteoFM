using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

/// <summary>
/// A final measurement was outside its limits, so there is a finding that somebody works on. There is one for each condition
/// of a work order, whatever is measured later.
/// </summary>
public sealed class ThresholdFollowUp : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid ConditionId { get; init; }

    /// <summary>The first measurement outside the limits.</summary>
    public required Guid ProofId { get; init; }

    /// <summary>The finding that came of it. Empty only in rows from before there were such findings.</summary>
    public Guid? FindingId { get; init; }

    /// <summary>The one of the work and of the finding. Set together with the finding.</summary>
    public Guid? FacilityId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
