using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Mail;

/// <summary>
/// The events whose consumers send something out of the installation. A test makes sure that each consumer is either
/// in this list or known to stay inside.
/// </summary>
public static class OutboundEvents
{
    public static IReadOnlyList<string> Types { get; } =
    [
        AccountRecoveryService.ResetRequestedEvent,
        AccountRecoveryService.ConfirmationRequestedEvent,
        AccountChanges.ChangedEvent,
        IdentityLinks.ApprovedEvent,
        InvitationService.MailRequestedEvent,
        JoinService.ProofRequestedEvent,
        JoinRequestService.ApprovedEvent,
        NotificationDelivery.MailRequestedEvent,
        PdfMailService.RequestedEvent,
    ];
}
