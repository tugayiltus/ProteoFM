using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkPermits;

/// <summary>How far a permit has come.</summary>
public enum WorkPermitState
{
    Draft,
    Submitted,

    /// <summary>Somebody who has no part in the work has read it. It still waits for the approval.</summary>
    Reviewed,

    /// <summary>It may be started. The work itself still may not begin.</summary>
    Approved,

    /// <summary>The preconditions were confirmed at the place. Only now the crew may work.</summary>
    Active,

    /// <summary>The crew has left the place in order.</summary>
    HandedBack,

    Closed,
    Refused,

    /// <summary>The applicant does not need it any more.</summary>
    Withdrawn,

    /// <summary>Stopped before its end. It does not go on; a renewal is approved again.</summary>
    Suspended,

    Expired,

    /// <summary>A renewal of it was started.</summary>
    Renewed,
}

/// <summary>Why a permit was stopped before its end.</summary>
public enum PermitStop
{
    /// <summary>A person has stopped it and wrote why.</summary>
    ByPerson,

    /// <summary>The work has another place, asset, kind or category since the approval.</summary>
    ScopeChanged,
}

/// <summary>
/// The word that a crew may do dangerous work: one work order, at one place, in one period, with these people and measures.
/// It is not the leave of a person.
/// </summary>
public sealed class WorkPermit : ITenantOwned
{
    public const string Subject = "work_permit";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid PermitTypeId { get; init; }

    public required Guid TypeVersionId { get; set; }

    public WorkPermitState State { get; set; } = WorkPermitState.Draft;

    /// <summary>The user who asks for it. Never the one who approves it.</summary>
    public required Guid ApplicantId { get; init; }

    /// <summary>Where the work was when the permit was written. Only compared, like the three that follow.</summary>
    public Guid? ScopeLocationId { get; set; }

    public Guid? ScopeAssetId { get; set; }

    public required Guid ScopeWorkTypeId { get; set; }

    public Guid? ScopeCategoryId { get; set; }

    public required DateTimeOffset ValidFrom { get; set; }

    /// <summary>The permit is worth nothing from this moment on.</summary>
    public required DateTimeOffset ValidUntil { get; set; }

    /// <summary>Measures for this place, in addition to those of the type.</summary>
    public string? ExtraMeasures { get; set; }

    /// <summary>The permit whose work goes on with this one.</summary>
    public Guid? RenewedFromId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? SubmittedAt { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public Guid? ReviewedBy { get; set; }

    /// <summary>When it was approved or refused.</summary>
    public DateTimeOffset? DecidedAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public string? DecisionNote { get; set; }

    /// <summary>The signature of the approver, a picture of the work. Null when the check for harm took it away.</summary>
    public Guid? ApprovalFileId { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public Guid? StartedBy { get; set; }

    public DateTimeOffset? StoppedAt { get; set; }

    /// <summary>Null when the system stopped it.</summary>
    public Guid? StoppedBy { get; set; }

    public PermitStop? StopReason { get; set; }

    public string? StopNote { get; set; }

    public DateTimeOffset? HandedBackAt { get; set; }

    public Guid? HandedBackBy { get; set; }

    public string? HandBackNote { get; set; }

    /// <summary>The signature of the person who handed the place back.</summary>
    public Guid? HandBackFileId { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public Guid? ClosedBy { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>A person who may work under the permit.</summary>
public sealed class WorkPermitCrewMember : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid PermitId { get; init; }

    public required Guid MembershipId { get; init; }
}
