using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Mail;

/// <summary>Sends the PDF of a work order in its present state, if the recipient still sees the work.</summary>
public sealed class WorkOrderPdfMail(
    ProteoDbContext context, WorkOrderAccess access, WorkOrderPdfService pdf, SmtpMailSender sender) : IOutboxConsumer
{
    public string Name => "work-order-pdf-mail";

    public string EventType => PdfMailService.RequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (workOrderId, senderId, recipientId) =
            JsonSerializer.Deserialize<PdfMailEvent>(message.Payload, JsonSerializerOptions.Web)!;
        var address = await context.MemberProfiles.Where(profile => profile.UserId == recipientId)
            .Select(profile => profile.Email).SingleOrDefaultAsync(cancellationToken);
        // The policies of the worker also show postponed work of other organizations.
        var work = await context.WorkOrders.AsNoTracking().SingleOrDefaultAsync(
            row => row.TenantId == message.TenantId && row.Id == workOrderId, cancellationToken);
        if (address is null || work is null
            || !await access.CanSeeAsync(recipientId, workOrderId, cancellationToken))
        {
            // The recipient left, or lost the work, since the planner sent it.
            return;
        }

        var sheet = await pdf.ReadAsync(work, cancellationToken);
        var locale = await context.ReadLanguageAsync(recipientId, cancellationToken);
        var from = await context.MemberProfiles.Where(profile => profile.UserId == senderId)
            .Select(profile => profile.DisplayName).SingleOrDefaultAsync(cancellationToken);
        var file = pdf.Draw(sheet, locale);
        await sender.SendAsync(
            message.Id, address, WorkOrderPdfTexts.In(locale).Fill(sheet, from ?? sheet.Organization),
            new MailAttachment(file.Name, WorkOrderPdf.ContentType, file.Content), cancellationToken);
    }
}
