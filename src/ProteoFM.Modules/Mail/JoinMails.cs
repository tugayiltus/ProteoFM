using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Mail;

/// <summary>Writes the link that proves an address and creates its code here, so no event ever holds the code.</summary>
public sealed class JoinProofMail(
    ProteoDbContext context, SmtpMailSender sender, IOptions<MailOptions> options) : IOutboxConsumer
{
    public string Name => "join-proof-mail";

    public string EventType => JoinService.ProofRequestedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (id, language) = JsonSerializer.Deserialize<JoinProofEvent>(message.Payload, JsonSerializerOptions.Web)!;
        var proof = await context.JoinProofs.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (proof is null)
        {
            // It was used or replaced since then.
            return;
        }

        var code = LinkCode.Create();
        proof.CodeHash = LinkCode.Hash(code);
        await context.SaveChangesAsync(cancellationToken);
        var tenant = await context.Tenants.SingleAsync(cancellationToken);
        await sender.SendAsync(
            message.Id, proof.Email,
            AccountMailTexts.In(Languages.Choose(language, tenant.DefaultLocale)).JoinProof
                .Fill(tenant.Name, options.Value.CreateLink("/join/request", $"code={code}")),
            cancellationToken);
    }
}

/// <summary>Tells a person that the request was approved, and where to sign in.</summary>
public sealed class JoinApprovedMail(
    ProteoDbContext context, SmtpMailSender sender, IOptions<MailOptions> options) : IOutboxConsumer
{
    public string Name => "join-approved-mail";

    public string EventType => JoinRequestService.ApprovedEvent;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var id = JsonSerializer.Deserialize<JoinApprovedEvent>(message.Payload, JsonSerializerOptions.Web)!.RequestId;
        var request = await context.JoinRequests.AsNoTracking().SingleAsync(row => row.Id == id, cancellationToken);
        if (!request.HasAddress)
        {
            return;
        }

        var language = await context.ReadLanguageAsync(request.UserId, cancellationToken);
        var tenant = await context.Tenants.SingleAsync(cancellationToken);
        await sender.SendAsync(
            message.Id, request.Email,
            AccountMailTexts.In(language).JoinApproved
                .Fill(tenant.Name, options.Value.CreateSignInLink(tenant.Slug)),
            cancellationToken);
    }
}
