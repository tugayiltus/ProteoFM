using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Notifications;

internal sealed record NotificationMailRequest(int Schema, Guid NotificationId);

/// <summary>
/// Turns an event into one notification for each person who may still see the work, the finding, the leave or the conversation, or added the file, and wants to know. The mail is an
/// event of its own, so a mail server that is down does not hold back the notification.
/// </summary>
public sealed class NotificationDelivery(
    ProteoDbContext context, NotificationAccess access, EventRecorder events, TimeProvider clock) : IOutboxConsumer
{
    public const string MailRequestedEvent = "notification.mail_requested";
    private const int Schema = 1;

    public string Name => "notification";

    public string EventType => Notifier.RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var request = JsonSerializer.Deserialize<NotificationRequest>(message.Payload, JsonSerializerOptions.Web)!;
        if (await IsAboutSampleAsync(request, cancellationToken))
        {
            return;
        }

        var told = await context.Notifications.Where(row => row.EventKey == request.EventKey)
            .Select(row => row.UserId).ToListAsync(cancellationToken);
        foreach (var reasons in request.Targets.GroupBy(target => target.UserId, target => target.Kind))
        {
            var user = reasons.Key;
            if (told.Contains(user))
            {
                continue;
            }

            var preferences = await access.PreferencesOfAsync(user, cancellationToken);
            var mail = await access.MailPreferencesOfAsync(user, cancellationToken);
            foreach (var kind in reasons.Where(preferences.Allows))
            {
                if (await access.MayReadAsync(user, request.WorkOrderId, request.FindingId, request.LeaveRequestId,
                    request.ControlPlanId, request.CertificateId, request.RoundId, request.ProposalId, request.VendorId,
                    request.ConversationId, request.PatrolRoundId, request.IncidentId,
                    request.EnvironmentObligationId, kind, cancellationToken))
                {
                    if (!await KnowsOfMessagesAsync(user, request.ConversationId, kind, cancellationToken))
                    {
                        Add(message, request, user, kind, preferences.Email && mail.Allows(kind));
                    }

                    break;
                }
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// One unread notification says that there are new messages in a conversation. More of them would say nothing new. A
    /// message that names the person always has its own.
    /// </summary>
    private async Task<bool> KnowsOfMessagesAsync(
        Guid userId, Guid? conversationId, NotificationKind kind, CancellationToken cancellationToken) =>
        kind == NotificationKind.MessageReceived && await context.Notifications.AnyAsync(
            row => row.UserId == userId && row.ConversationId == conversationId && row.Kind == kind && row.ReadAt == null,
            cancellationToken);

    /// <summary>Samples stay silent: no notification, and so no mail or text message (ADR-0039).</summary>
    private async Task<bool> IsAboutSampleAsync(NotificationRequest request, CancellationToken cancellationToken) =>
        await context.WorkOrders.AnyAsync(
            row => row.SampleSetId != null && (row.Id == request.WorkOrderId
                || context.Files.Any(file => file.Id == request.FileId && file.WorkOrderId == row.Id)), cancellationToken)
        || (request.FileId is { } fileId && await context.Assets.AnyAsync(
            row => row.SampleSetId != null
                && context.Files.Any(file => file.Id == fileId && file.AssetId == row.Id), cancellationToken))
        || (request.FindingId is { } findingId && await context.Findings.AnyAsync(
            row => row.Id == findingId
                && (context.WorkOrders.Any(work => work.Id == row.WorkOrderId && work.SampleSetId != null)
                    || context.Assets.Any(asset => asset.Id == row.AssetId && asset.SampleSetId != null)
                    || context.Facilities.Any(facility => facility.Id == row.FacilityId && facility.SampleSetId != null)),
            cancellationToken))
        || (request.RoundId is { } roundId && await context.Facilities.AnyAsync(
            row => row.SampleSetId != null
                && context.CleaningRounds.Any(round => round.RoundId == roundId && round.FacilityId == row.Id),
            cancellationToken))
        || (request.ProposalId is { } proposalId && await context.StockProposals.AnyAsync(
            row => row.Id == proposalId && context.Facilities.Any(
                facility => facility.Id == row.FacilityId && facility.SampleSetId != null), cancellationToken))
        || (request.PatrolRoundId is { } patrolId && await context.Facilities.AnyAsync(
            row => row.SampleSetId != null
                && context.PatrolRounds.Any(patrol => patrol.RoundId == patrolId && patrol.FacilityId == row.Id),
            cancellationToken))
        || (request.IncidentId is { } incidentId && await context.Facilities.AnyAsync(
            row => row.SampleSetId != null
                && context.SecurityIncidents.Any(incident => incident.Id == incidentId && incident.FacilityId == row.Id),
            cancellationToken))
        || (request.EnvironmentObligationId is { } obligationId && await context.Facilities.AnyAsync(
            row => row.SampleSetId != null && context.EnvironmentObligations.Any(
                obligation => obligation.Id == obligationId && obligation.FacilityId == row.Id),
            cancellationToken));

    private void Add(OutboxMessage message, NotificationRequest request, Guid user, NotificationKind kind, bool byMail)
    {
        var row = new Notification
        {
            Id = Guid.CreateVersion7(),
            TenantId = message.TenantId,
            UserId = user,
            WorkOrderId = request.WorkOrderId,
            FileId = request.FileId,
            FindingId = request.FindingId,
            LeaveRequestId = request.LeaveRequestId,
            ControlPlanId = request.ControlPlanId,
            CertificateId = request.CertificateId,
            RoundId = request.RoundId,
            ProposalId = request.ProposalId,
            VendorId = request.VendorId,
            ConversationId = request.ConversationId,
            PatrolRoundId = request.PatrolRoundId,
            IncidentId = request.IncidentId,
            EnvironmentObligationId = request.EnvironmentObligationId,
            Kind = kind,
            EventKey = request.EventKey,
            ActorId = request.ActorId,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(row);
        if (byMail)
        {
            events.Publish(MailRequestedEvent, $"{row.Id}", new NotificationMailRequest(Schema, row.Id));
        }
    }
}
