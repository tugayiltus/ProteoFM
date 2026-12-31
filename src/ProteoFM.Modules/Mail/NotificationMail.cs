using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Mail;

/// <summary>Sends a notification by mail, if its person may still see what it is about and still wants mail.</summary>
public sealed class NotificationMail(
    ProteoDbContext context, NotificationAccess access, PersonDirectory people, SmtpMailSender sender,
    IOptions<MailOptions> options)
    : IOutboxConsumer
{
    /// <summary>Stands where the name would be, when the name could say what happened in an incident.</summary>
    private const string Withheld = "–";

    public string Name => "notification-mail";

    public string EventType => NotificationDelivery.MailRequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var request = JsonSerializer.Deserialize<NotificationMailRequest>(message.Payload, JsonSerializerOptions.Web)!;
        var row = await context.Notifications.AsNoTracking()
            .SingleAsync(row => row.Id == request.NotificationId, cancellationToken);
        var preferences = await access.PreferencesOfAsync(row.UserId, cancellationToken);
        var mail = await access.MailPreferencesOfAsync(row.UserId, cancellationToken);
        var person = await context.MemberProfiles.Where(profile => profile.UserId == row.UserId)
            .Select(profile => new { profile.Email, profile.Locale }).SingleOrDefaultAsync(cancellationToken);
        if (person?.Email is not { } address || !preferences.Email || !preferences.Allows(row.Kind) || !mail.Allows(row.Kind)
            || !await access.MayReadAsync(row.UserId, row.WorkOrderId, row.FindingId, row.LeaveRequestId,
                row.ControlPlanId, row.CertificateId, row.RoundId, row.ProposalId, row.VendorId, row.ConversationId,
                row.PatrolRoundId, row.IncidentId, row.EnvironmentObligationId, row.Kind, cancellationToken))
        {
            return;
        }

        if (row.LeaveRequestId is { } leaveId)
        {
            var leave = await context.LeaveRequests.AsNoTracking().SingleAsync(one => one.Id == leaveId, cancellationToken);
            var days = string.Create(
                CultureInfo.InvariantCulture, $"{leave.FirstDay:yyyy-MM-dd} – {leave.LastDay:yyyy-MM-dd}");
            var name = row.Kind is NotificationKind.LeaveRequested
                ? (await people.ReadAsync([leave.MembershipId], cancellationToken))[0].Name
                : null;
            await SendWithoutNumberAsync(
                message, address, person.Locale, row.Kind, name is null ? days : $"{name}, {days}",
                options.Value.CreateLeaveLink(isOwn: name is null), cancellationToken);
            return;
        }

        if (row.WorkOrderId is null)
        {
            var (name, link) = await DescribeSubjectAsync(row, cancellationToken);
            if (name is not null)
            {
                await SendWithoutNumberAsync(message, address, person.Locale, row.Kind, name, link, cancellationToken);
            }

            return;
        }

        var work = await context.WorkOrders.AsNoTracking()
            .SingleAsync(work => work.Id == row.WorkOrderId, cancellationToken);
        var tenant = await context.Tenants.Select(tenant => new { tenant.Name, tenant.DefaultLocale })
            .SingleAsync(cancellationToken);
        var workLink = NotificationAccess.IsForRequester(row.Kind)
            ? options.Value.CreateRequestLink(work.Id)
            : options.Value.CreateWorkOrderLink(work.Id);
        await sender.SendAsync(
            message.Id, address,
            NotificationMailTexts.In(Languages.Choose(person.Locale, tenant.DefaultLocale))
                .Write(row.Kind, work.Number, work.Title, workLink, tenant.Name),
            cancellationToken);
    }

    /// <returns>No name for a file whose record is gone. Nobody can do anything about it any more.</returns>
    private async Task<(string? Name, string Link)> DescribeSubjectAsync(
        Notification row, CancellationToken cancellationToken)
    {
        if (row.FindingId is { } findingId)
        {
            return (
                await context.Findings.Where(finding => finding.Id == findingId).Select(finding => finding.Title)
                    .SingleAsync(cancellationToken),
                options.Value.CreateFindingLink(findingId));
        }

        if (row.RoundId is { } roundId)
        {
            return (
                await context.CleaningRounds.Where(round => round.RoundId == roundId)
                    .Select(round => context.Locations.Where(place => place.Id == round.ZoneId).Select(place => place.Name)
                        .Single())
                    .SingleAsync(cancellationToken),
                options.Value.CreateCleaningRoundLink(roundId));
        }

        if (row.ConversationId is { } conversationId)
        {
            // Who has written or in which department. Nothing of the message goes into a mail.
            return (
                await context.Conversations.Where(conversation => conversation.Id == conversationId)
                    .Select(conversation => context.Departments
                        .Where(department => department.Id == conversation.DepartmentId)
                        .Select(department => department.Name).SingleOrDefault())
                    .SingleAsync(cancellationToken)
                ?? await context.MemberProfiles.Where(profile => profile.UserId == row.ActorId)
                    .Select(profile => profile.DisplayName).SingleOrDefaultAsync(cancellationToken),
                options.Value.CreateConversationLink(conversationId));
        }

        if (row.PatrolRoundId is { } patrolId)
        {
            return (
                await context.InspectionRounds.Where(round => round.Id == patrolId)
                    .Join(
                        context.InspectionPrograms, round => round.ProgramId, program => program.Id,
                        (_, program) => program.Name)
                    .SingleAsync(cancellationToken),
                options.Value.CreatePatrolLink(patrolId));
        }

        if (row.IncidentId is { } incidentId)
        {
            return (Withheld, options.Value.CreateIncidentLink(incidentId));
        }

        if (row.ControlPlanId is { } planId)
        {
            return (
                await context.ControlPlans.Where(plan => plan.Id == planId).Select(plan => plan.Title)
                    .SingleAsync(cancellationToken),
                options.Value.CreateNotificationsLink());
        }

        if (row.EnvironmentObligationId is { } obligationId)
        {
            return (
                await context.EnvironmentObligations.Where(duty => duty.Id == obligationId).Select(duty => duty.Name)
                    .SingleAsync(cancellationToken),
                options.Value.CreateNotificationsLink());
        }

        if (row.CertificateId is { } certificateId)
        {
            return (
                await context.Certificates.Where(paper => paper.Id == certificateId).Select(paper => paper.Name)
                    .SingleAsync(cancellationToken),
                options.Value.CreateNotificationsLink());
        }

        if (row.ProposalId is { } proposalId)
        {
            return (
                await context.Parts.Where(part => context.StockProposals.Any(
                        proposal => proposal.Id == proposalId && proposal.PartId == part.Id))
                    .Select(part => part.Name).SingleAsync(cancellationToken),
                options.Value.CreateNotificationsLink());
        }

        if (row.VendorId is { } vendorId)
        {
            return (
                await context.Vendors.Where(vendor => vendor.Id == vendorId).Select(vendor => vendor.Name)
                    .SingleAsync(cancellationToken),
                options.Value.CreateNotificationsLink());
        }

        return (
            await context.Files.Where(file => file.Id == row.FileId)
                .Select(file => file.Purpose == FilePurpose.Incident ? Withheld : file.Name)
                .SingleOrDefaultAsync(cancellationToken),
            options.Value.CreateNotificationsLink());
    }

    /// <summary>For a file, a finding, a round, a control, a leave, low stock, a vendor or a conversation, which have no number.</summary>
    private async Task SendWithoutNumberAsync(
        OutboxMessage message, string address, string? locale, NotificationKind kind, string name,
        string link, CancellationToken cancellationToken)
    {
        var tenant = await context.Tenants.Select(tenant => new { tenant.Name, tenant.DefaultLocale })
            .SingleAsync(cancellationToken);
        await sender.SendAsync(
            message.Id, address,
            NotificationMailTexts.In(locale ?? tenant.DefaultLocale)
                .WriteWithoutNumber(kind, name, link, tenant.Name),
            cancellationToken);
    }
}
