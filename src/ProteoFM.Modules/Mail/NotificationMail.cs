using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Mail;

/// <summary>Sends a notification by mail, if its person may still see the work and still wants mail.</summary>
public sealed class NotificationMail(
    ProteoDbContext context, NotificationAccess access, SmtpMailSender sender, IOptions<MailOptions> options)
    : IOutboxConsumer
{
    public string Name => "notification-mail";

    public string EventType => NotificationDelivery.MailRequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var request = JsonSerializer.Deserialize<NotificationMailRequest>(message.Payload, JsonSerializerOptions.Web)!;
        var row = await context.Notifications.AsNoTracking()
            .SingleAsync(row => row.Id == request.NotificationId, cancellationToken);
        var preferences = await access.PreferencesOfAsync(row.UserId, cancellationToken);
        var person = await context.MemberProfiles.Where(profile => profile.UserId == row.UserId)
            .Select(profile => new { profile.Email, profile.Locale }).SingleOrDefaultAsync(cancellationToken);
        if (person?.Email is not { } address || !preferences.Email || !preferences.Allows(row.Kind)
            || !await access.MayReadAsync(row.UserId, row.WorkOrderId, row.Kind, cancellationToken))
        {
            return;
        }

        var work = await context.WorkOrders.AsNoTracking()
            .SingleAsync(work => work.Id == row.WorkOrderId, cancellationToken);
        var tenant = await context.Tenants.Select(tenant => new { tenant.Name, tenant.DefaultLocale })
            .SingleAsync(cancellationToken);
        var link = NotificationAccess.IsForRequester(row.Kind)
            ? options.Value.CreateRequestLink(work.Id)
            : options.Value.CreateWorkOrderLink(work.Id);
        await sender.SendAsync(
            message.Id, address,
            NotificationMailTexts.In(Languages.Choose(person.Locale, tenant.DefaultLocale))
                .Write(row.Kind, work.Number, work.Title, link, tenant.Name),
            cancellationToken);
    }
}
