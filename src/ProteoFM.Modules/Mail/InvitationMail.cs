using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Mail;

/// <summary>Writes the invitation and creates its code here, so no table and no event ever holds the code.</summary>
public sealed class InvitationMail(
    ProteoDbContext context, SmtpMailSender sender, IOptions<MailOptions> options) : IOutboxConsumer
{
    public string Name => "invitation-mail";

    public string EventType => InvitationService.MailRequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var requested = JsonSerializer.Deserialize<InvitationEvent>(message.Payload, JsonSerializerOptions.Web)!;
        var invitation = await context.Invitations.SingleOrDefaultAsync(
            row => row.Id == requested.InvitationId && row.Version == requested.Version
                && row.Status == InvitationStatus.Pending, cancellationToken);
        if (invitation is null)
        {
            // It was taken back, accepted or sent again since then.
            return;
        }

        var tenant = await context.Tenants.Select(row => new { row.Name, row.DefaultLocale })
            .SingleAsync(cancellationToken);
        var text = AccountMailTexts.In(tenant.DefaultLocale).Invitation;
        var code = InvitationCode.Create();
        invitation.CodeHash = InvitationCode.Hash(code);
        await context.SaveChangesAsync(cancellationToken);
        await sender.SendAsync(
            message.Id, invitation.Email, WithName(text.Subject, tenant.Name),
            WithName(text.Body, tenant.Name).Replace(
                AccountMailTexts.LinkPlaceholder, options.Value.CreateLink("/invitations/accept", $"code={code}"),
                StringComparison.Ordinal),
            cancellationToken);
    }

    private static string WithName(string text, string organization) =>
        text.Replace(AccountMailTexts.OrganizationPlaceholder, organization, StringComparison.Ordinal);
}
