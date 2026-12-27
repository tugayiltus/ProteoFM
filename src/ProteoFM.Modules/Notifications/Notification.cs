using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Notifications;

/// <summary>Why somebody is told about a piece of work, a file, a finding, a round of cleaning, a patrol, an incident, a control or an
/// environment obligation.</summary>
public enum NotificationKind
{
    Assigned,

    /// <summary>For the person who asked. The link leads to the portal.</summary>
    RequestApproved,

    /// <summary>For the person who asked. The link leads to the portal.</summary>
    RequestRejected,

    Submitted,
    Returned,
    Closed,
    Reopened,
    Cancelled,
    Commented,
    Mentioned,
    Reminder,

    /// <summary>A promised time comes near or is over.</summary>
    Escalated,

    /// <summary>The target of planned maintenance moved.</summary>
    Rescheduled,

    /// <summary>For the person who added a file in which something harmful was found.</summary>
    FileRefused,

    /// <summary>For the person who added a file that the scanner cannot look into.</summary>
    FileUncheckable,

    /// <summary>For the person who is responsible for the correction from now on, or until another time.</summary>
    FindingAssigned,

    /// <summary>A correction is due soon.</summary>
    FindingDue,

    /// <summary>The due time of a correction is over.</summary>
    FindingOverdue,

    /// <summary>A correction has reached a level of the escalation rules.</summary>
    FindingEscalated,

    /// <summary>The correction was not enough and is owed again.</summary>
    FindingReopened,

    /// <summary>A round of cleaning was not finished in time.</summary>
    CleaningRoundLate,

    /// <summary>A round of cleaning ended without a place that it should have cleaned.</summary>
    CleaningPlaceLeftOut,

    /// <summary>A request waits for the word of this person before the planners decide.</summary>
    ApprovalRequested,

    /// <summary>A control of an asset is due soon.</summary>
    ControlDue,

    /// <summary>A certificate of an asset ends soon.</summary>
    CertificateEnding,

    /// <summary>A technician asks for help, or that somebody else takes the work over.</summary>
    SupportRequested,

    /// <summary>A planner has decided about that request.</summary>
    SupportDecided,

    /// <summary>Nobody visited a point of a patrol in its time.</summary>
    PatrolPointMissed,

    /// <summary>A security incident was recorded.</summary>
    IncidentReported,

    /// <summary>Nobody has answered a security incident in time.</summary>
    IncidentUnanswered,

    /// <summary>The review of a security incident sent it back.</summary>
    IncidentReturned,

    /// <summary>A permit for dangerous work waits for somebody who may approve it.</summary>
    WorkPermitSubmitted,

    /// <summary>The permit that this person asked for was approved or refused.</summary>
    WorkPermitDecided,

    /// <summary>A permit counts no more, so the work under it rests.</summary>
    WorkPermitEnded,

    /// <summary>A record of an environment obligation is late or outside the limits, or a document of it has ended.</summary>
    EnvironmentBreached,

    /// <summary>A document of an environment obligation ends soon.</summary>
    EnvironmentDocumentEnding,
}

/// <summary>
/// Tells one person about one event. It keeps no text: what the person reads is made from the present state and the
/// present rights.
/// </summary>
public sealed class Notification : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    /// <summary>Null exactly when the notification is about a file, a finding, a round of cleaning, a patrol, an incident, a control, a certificate or an
    /// environment obligation.</summary>
    public required Guid? WorkOrderId { get; init; }

    /// <summary>The refused file. Its record can be gone.</summary>
    public Guid? FileId { get; init; }

    public Guid? FindingId { get; init; }

    public Guid? ControlPlanId { get; init; }

    public Guid? CertificateId { get; init; }

    /// <summary>The round of cleaning.</summary>
    public Guid? RoundId { get; init; }

    /// <summary>The patrol.</summary>
    public Guid? PatrolRoundId { get; init; }

    /// <summary>The security incident.</summary>
    public Guid? IncidentId { get; init; }

    public Guid? EnvironmentObligationId { get; init; }

    public required NotificationKind Kind { get; init; }

    /// <summary>Names the event. A person has one notification for it, however often the event is delivered.</summary>
    public required string EventKey { get; init; }

    /// <summary>Who caused it, or null for the system.</summary>
    public Guid? ActorId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? ReadAt { get; set; }
}
