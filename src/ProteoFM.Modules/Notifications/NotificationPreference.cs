using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Notifications;

/// <summary>What a person wants to be told in one organization. Everything is on until they change it.</summary>
/// <param name="Comments">New comments on work they have a part in.</param>
/// <param name="Mentions">Comments that name them.</param>
/// <param name="Overdue">Reminders, and promised times that come near or are over.</param>
/// <param name="Status">Assignments, decisions and every other step of the work. A question for a decision and an incident always come.</param>
/// <param name="Email">A message for each notification as well.</param>
/// <param name="Stock">A part runs low. On as well for a client that does not know the choice yet.</param>
public sealed record NotificationPreferences(
    [property: JsonRequired] bool Comments, [property: JsonRequired] bool Mentions, [property: JsonRequired] bool Overdue,
    [property: JsonRequired] bool Status, [property: JsonRequired] bool Email, bool Stock = true)
{
    public static NotificationPreferences Default { get; } = new(true, true, true, true, true);

    public bool Allows(NotificationKind kind) => kind switch
    {
        NotificationKind.Commented => Comments,
        NotificationKind.Mentioned => Mentions,
        NotificationKind.Reminder or NotificationKind.Escalated or NotificationKind.FindingDue
            or NotificationKind.FindingOverdue or NotificationKind.FindingEscalated or NotificationKind.ControlDue
            or NotificationKind.CertificateEnding or NotificationKind.CleaningRoundLate
            or NotificationKind.VendorDocumentEnding or NotificationKind.VendorContractEnding
            or NotificationKind.PatrolPointMissed or NotificationKind.EnvironmentBreached
            or NotificationKind.EnvironmentDocumentEnding => Overdue,

        // Nobody else does this work, so it is not one of the messages that can be turned off.
        NotificationKind.ApprovalRequested or NotificationKind.WorkPermitSubmitted => true,

        // Whoever works on without knowing it is in danger.
        NotificationKind.WorkPermitEnded => true,
        NotificationKind.StockLow => Stock,

        // They have a choice of their own, which also depends on the conversation.
        NotificationKind.MessageReceived or NotificationKind.MessageMentioned => true,

        // The chain of an incident must reach somebody.
        NotificationKind.IncidentReported or NotificationKind.IncidentUnanswered or NotificationKind.IncidentReturned => true,
        _ => Status,
    };
}

/// <summary>
/// Which of the notifications come by mail as well. A mail follows a notification, so a kind that is off in the
/// application sends none, and without <see cref="NotificationPreferences.Email"/> there is no mail at all.
/// </summary>
/// <param name="Messages">Messages in conversations.</param>
public sealed record MailPreferences(
    [property: JsonRequired] bool Comments, [property: JsonRequired] bool Mentions, [property: JsonRequired] bool Overdue,
    [property: JsonRequired] bool Status, [property: JsonRequired] bool Messages)
{
    public static MailPreferences Default { get; } = new(true, true, true, true, true);

    public bool Allows(NotificationKind kind) =>
        kind is NotificationKind.MessageReceived or NotificationKind.MessageMentioned
            ? Messages
            : new NotificationPreferences(Comments, Mentions, Overdue, Status, Email: true).Allows(kind);
}

/// <summary>Which messages make a notification. Each choice has what the next one has, and more.</summary>
public enum MessageChoice
{
    All,

    /// <summary>Messages between two people, and those that name the person.</summary>
    Direct,

    /// <summary>Only messages that name the person.</summary>
    Mentions,

    Silent,
}

public sealed record MessagePreference([property: JsonRequired] MessageChoice Messages);

/// <summary>The stored choice of one person. There is no row before the first change.</summary>
public sealed class NotificationPreference : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required bool Comments { get; init; }

    public required bool Mentions { get; init; }

    public required bool Overdue { get; init; }

    public required bool Status { get; init; }

    public required bool Email { get; init; }

    public required bool Stock { get; init; }

    public MessageChoice Messages { get; init; }

    public bool EmailComments { get; init; }

    public bool EmailMentions { get; init; }

    public bool EmailOverdue { get; init; }

    public bool EmailStatus { get; init; }

    public bool EmailMessages { get; init; }
}
