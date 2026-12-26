using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Mail;

/// <summary>Tells a member that somebody handed the administration of the organization over.</summary>
public sealed class AdministrationMail(
    ProteoDbContext context, SmtpMailSender sender, IOptions<MailOptions> options) : IOutboxConsumer
{
    public string Name => "administration-mail";

    public string EventType => AdministrationHandover.ReceivedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var userId = JsonSerializer.Deserialize<AdministrationReceivedEvent>(
            message.Payload, JsonSerializerOptions.Web)!.UserId;
        var person = await context.MemberProfiles.Where(row => row.UserId == userId && row.Email != null)
            .Select(row => new { row.Email, row.Locale }).SingleOrDefaultAsync(cancellationToken);
        if (person is null)
        {
            // The provider of the organization gave no address, or the person has left since then.
            return;
        }

        var tenant = await context.Tenants.SingleAsync(cancellationToken);
        await sender.SendAsync(
            message.Id, person.Email!,
            AccountMailTexts.In(person.Locale ?? tenant.DefaultLocale).AdministrationReceived
                .Fill(tenant.Name, options.Value.CreateSignInLink(tenant.Slug)),
            cancellationToken);
    }
}
