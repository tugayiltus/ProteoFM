using ProteoFM.Modules.Data;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.Findings;

public enum FindingSeverity
{
    Low,
    Medium,
    High,
    Critical,
}

public enum FindingState
{
    Open,

    /// <summary>Somebody is responsible until a due time.</summary>
    InCorrection,

    /// <summary>The correction was handed over. A second person looks at it.</summary>
    AwaitingVerification,
    Closed,

    /// <summary>A verification failed, or somebody opened it again. The correction is owed once more.</summary>
    Reopened,
}

/// <summary>Something that is not as it should be, until a second person has seen that it was corrected.</summary>
public sealed class Finding : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "finding";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The inspection with the failed item. Empty when it comes from a measurement or a person.</summary>
    public Guid? InspectionId { get; init; }

    /// <summary>The question that failed. Set together with the inspection.</summary>
    public Guid? FieldId { get; init; }

    /// <summary>The work during which it was found.</summary>
    public Guid? WorkOrderId { get; init; }

    public Guid? AssetId { get; init; }

    /// <summary>Empty when it is directly in the facility.</summary>
    public Guid? LocationId { get; init; }

    /// <summary>The procedure calls the question critical. The severity then stays critical.</summary>
    public bool IsCriticalQuestion { get; init; }

    /// <summary>The question that failed, what was measured, or what the person called it.</summary>
    public required string Title { get; init; }

    public string? Description { get; init; }

    /// <summary>The piece that the person named while handing in. The corrective work shows it.</summary>
    public string? SerialNumber { get; init; }

    /// <summary>The person said that a company from outside is needed. Nothing is ordered by it.</summary>
    public bool NeedsService { get; init; }

    public required FindingSeverity Severity { get; set; }

    public FindingState State { get; set; }

    /// <summary>The one work order that corrects it. It stays also when that work was cancelled.</summary>
    public Guid? CorrectiveWorkOrderId { get; set; }

    /// <summary>
    /// For a finding of a cleaning round: the work about the same matter whose category counts for new work. It is stored with the
    /// report, or with the first work of the matter when there was none yet, and stays. Empty for the finding of that first work.
    /// </summary>
    public Guid? OriginWorkOrderId { get; set; }

    /// <summary>The membership of the person who sees to the correction.</summary>
    public Guid? ResponsibleId { get; set; }

    public DateTimeOffset? DueAt { get; set; }

    /// <summary>When this due time was agreed. The escalation levels count from here.</summary>
    public DateTimeOffset? DueSetAt { get; set; }

    /// <summary>The levels as they were when the due time was agreed. A later change of the rules does not touch them.</summary>
    public List<EscalationLevel> EscalationLevels { get; set; } = [];

    /// <summary>How many notices of the schedule are done. Only a new due time starts again.</summary>
    public int NoticesSent { get; set; }

    /// <summary>When the worker looks again. Empty while nobody owes a correction.</summary>
    public DateTimeOffset? NextNoticeAt { get; set; }

    /// <summary>When the last correction was handed over. A reopening leaves it.</summary>
    public DateTimeOffset? CorrectedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>One hand-over of a correction. Nobody can change it.</summary>
public sealed class FindingCorrection : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FindingId { get; init; }

    public required string RootCause { get; init; }

    public required string Correction { get; init; }

    /// <summary>What keeps it from happening again.</summary>
    public string? Prevention { get; init; }

    public required Guid CorrectedBy { get; init; }

    public required DateTimeOffset CorrectedAt { get; init; }
}

public enum VerificationOutcome
{
    Passed,
    Failed,

    /// <summary>It had passed, and somebody opened the finding again.</summary>
    Reopened,
}

/// <summary>What somebody decided about a correction. Nobody can change it.</summary>
public sealed class FindingVerification : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FindingId { get; init; }

    /// <summary>The correction that was looked at.</summary>
    public required Guid CorrectionId { get; init; }

    public required VerificationOutcome Outcome { get; init; }

    public required string Reason { get; init; }

    public required Guid DecidedBy { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }
}
