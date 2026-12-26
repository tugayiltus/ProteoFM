using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sms;

namespace ProteoFM.Modules.Mail;

/// <summary>Writes the code that confirms a number and creates it here, so no table and no event ever holds it.</summary>
public sealed class PhoneCodeMessage(
    ProteoDbContext context, ISmsSender sender, PhoneCodeSecrets secrets, TimeProvider clock) : IOutboxConsumer
{
    public string Name => "phone-code-message";

    public string EventType => PhoneCodes.RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (id, language) = JsonSerializer.Deserialize<PhoneCodeEvent>(message.Payload, JsonSerializerOptions.Web)!;
        var now = clock.GetUtcNow();
        var row = await context.PhoneCodes.SingleOrDefaultAsync(
            item => item.Id == id && item.Phone != null && item.UsedAt == null && item.ExpiresAt > now, cancellationToken);
        if (row is null)
        {
            // It has expired or was cleared since then.
            return;
        }

        var tenant = await context.Tenants.SingleAsync(cancellationToken);
        var code = secrets.Renew(row);
        await context.SaveChangesAsync(cancellationToken);
        await sender.SendAsync(
            message.Id, row.Phone!,
            SmsTexts.In(Languages.Choose(language, tenant.DefaultLocale)).FillCode(tenant.Name, code), cancellationToken);
    }
}

/// <summary>Writes the invitation to a phone number. Its code only lets the person name an email address.</summary>
public sealed class InvitationMessage(
    ProteoDbContext context, ISmsSender sender, IOptions<MailOptions> options) : IOutboxConsumer
{
    public string Name => "invitation-message";

    public string EventType => InvitationService.SmsRequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var requested = JsonSerializer.Deserialize<InvitationEvent>(message.Payload, JsonSerializerOptions.Web)!;
        var invitation = await context.Invitations.SingleOrDefaultAsync(
            row => row.Id == requested.InvitationId && row.Version == requested.Version
                && row.Status == InvitationStatus.Pending && row.Phone != null, cancellationToken);
        if (invitation is null)
        {
            // It was taken back or sent again since then.
            return;
        }

        var tenant = await context.Tenants.SingleAsync(cancellationToken);
        var code = LinkCode.Create();
        invitation.PhoneCodeHash = LinkCode.Hash(code);
        await context.SaveChangesAsync(cancellationToken);
        await sender.SendAsync(
            message.Id, invitation.Phone!,
            SmsTexts.In(tenant.DefaultLocale)
                .FillInvitation(tenant.Name, options.Value.CreateLink("/invitations/phone", $"code={code}")),
            cancellationToken);
    }
}
