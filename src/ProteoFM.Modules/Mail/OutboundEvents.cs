using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Manuals;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.Translations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Mail;

/// <summary>
/// The events whose consumers send something out of the installation. A test makes sure that each consumer is either
/// in this list or known to stay inside. The mail of a registration has no event: its sweep looks at the pause itself.
/// </summary>
public static class OutboundEvents
{
    public static IReadOnlyList<string> Types { get; } =
    [
        AccountRecoveryService.ResetRequestedEvent,
        AccountRecoveryService.ConfirmationRequestedEvent,
        AccountChanges.ChangedEvent,
        AdministrationHandover.ReceivedEvent,
        IdentityLinks.ApprovedEvent,
        InvitationService.MailRequestedEvent,
        InvitationService.SmsRequestedEvent,
        JoinService.ProofRequestedEvent,
        JoinRequestService.ApprovedEvent,
        LedgerDelivery.RequestedEvent,
        ManualStepDelivery.RequestedEvent,
        NotificationDelivery.MailRequestedEvent,
        InsightDelivery.RequestedEvent,
        PersonalDataRequestService.DecidedEvent,
        PdfMailService.RequestedEvent,
        PhoneCodes.RequestedEvent,
        ReportDelivery.RequestedEvent,
        SuggestionDelivery.RequestedEvent,
        TranscriptDelivery.RequestedEvent,
        TranslationDelivery.RequestedEvent,
        WebhookDelivery.RequestedEvent,
    ];
}
