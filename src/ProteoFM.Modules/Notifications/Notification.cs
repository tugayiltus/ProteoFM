using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Notifications;

/// <summary>Why somebody is told about a piece of work, a file, a finding or a leave.</summary>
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

    /// <summary>A request waits for the word of this person before the planners decide.</summary>
    ApprovalRequested,

    /// <summary>For the planners of a technician who asks for leave.</summary>
    LeaveRequested,

    /// <summary>For the person who asked for the leave.</summary>
    LeaveApproved,

    /// <summary>For the person who asked for the leave.</summary>
    LeaveRejected,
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

    /// <summary>Null exactly when the notification is about a file, a finding or a leave.</summary>
    public required Guid? WorkOrderId { get; init; }

    /// <summary>The refused file. Its record can be gone.</summary>
    public Guid? FileId { get; init; }

    public Guid? FindingId { get; init; }

    public Guid? LeaveRequestId { get; init; }

    public required NotificationKind Kind { get; init; }

    /// <summary>Names the event. A person has one notification for it, however often the event is delivered.</summary>
    public required string EventKey { get; init; }

    /// <summary>Who caused it, or null for the system.</summary>
    public Guid? ActorId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? ReadAt { get; set; }
}
