using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Notifications;

/// <summary>What a person wants to be told in one organization. Everything is on until they change it.</summary>
/// <param name="Comments">New comments on work they have a part in.</param>
/// <param name="Mentions">Comments that name them.</param>
/// <param name="Overdue">Reminders, and promised times that come near or are over.</param>
/// <param name="Status">Assignments, decisions and every other step of the work. A question for a decision always comes.</param>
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
            or NotificationKind.VendorDocumentEnding or NotificationKind.VendorContractEnding => Overdue,

        // Nobody else does this work, so it is not one of the messages that can be turned off.
        NotificationKind.ApprovalRequested => true,
        NotificationKind.StockLow => Stock,
        _ => Status,
    };
}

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
}
