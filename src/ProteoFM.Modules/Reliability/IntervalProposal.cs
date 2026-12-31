using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

public enum IntervalProposalState
{
    Open,
    Accepted,
    Rejected,
}

/// <summary>
/// Another interval for one maintenance plan, with its grounds. It never changes the plan: a person accepts or rejects it
/// with a reason, and both are kept (ADR-0084).
/// </summary>
public sealed class IntervalProposal : ITenantOwned
{
    public const string Subject = "interval_proposal";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PlanId { get; init; }

    /// <summary>The version of the plan that the figures rest on. An acceptance needs the same one.</summary>
    public required int PlanVersion { get; init; }

    public required string Method { get; init; }

    public required int MethodVersion { get; init; }

    public required RiskConfidence Confidence { get; init; }

    public required RiskReason Reason { get; init; }

    public required RecurrenceUnit PresentUnit { get; init; }

    public required int PresentEvery { get; init; }

    public required RecurrenceUnit ProposedUnit { get; init; }

    public required int ProposedEvery { get; init; }

    /// <summary>The period that was looked at. The plan had its present interval all the time.</summary>
    public required DateTimeOffset FromAt { get; init; }

    public required DateTimeOffset UntilAt { get; init; }

    /// <summary>The unplanned downtimes that began in the period.</summary>
    public required int Failures { get; init; }

    /// <summary>The work of a year, from the estimate of the plan.</summary>
    public required int PresentWorkMinutes { get; init; }

    public required int ProposedWorkMinutes { get; init; }

    /// <summary>The downtime of a year, planned and unplanned.</summary>
    public required int PresentDowntimeMinutes { get; init; }

    public required int ProposedDowntimeMinutes { get; init; }

    /// <summary>The work of the plan that the figures rest on.</summary>
    public required List<Guid> PlannedWorkIds { get; init; }

    /// <summary>The repairs of the asset that the figures rest on. Later their type or category can be another.</summary>
    public required List<Guid> RepairIds { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public IntervalProposalState State { get; set; }

    public string? DecisionReason { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public int Version { get; set; } = 1;
}
