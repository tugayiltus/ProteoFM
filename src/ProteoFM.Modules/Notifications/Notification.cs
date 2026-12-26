using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Notifications;

/// <summary>Why somebody is told about a piece of work or a file.</summary>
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

    /// <summary>A request waits for the word of this person before the planners decide.</summary>
    ApprovalRequested,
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

    /// <summary>Null exactly when the notification is about a file.</summary>
    public required Guid? WorkOrderId { get; init; }

    /// <summary>The refused file. Its record can be gone.</summary>
    public Guid? FileId { get; init; }

    public required NotificationKind Kind { get; init; }

    /// <summary>Names the event. A person has one notification for it, however often the event is delivered.</summary>
    public required string EventKey { get; init; }

    /// <summary>Who caused it, or null for the system.</summary>
    public Guid? ActorId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? ReadAt { get; set; }
}
