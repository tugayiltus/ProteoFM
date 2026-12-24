using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Mail;

/// <summary>Writes the messages about one account in the language of its person.</summary>
public sealed class AccountMailer(
    ProteoDbContext context, UserManager<User> users, SmtpMailSender sender, IOptions<MailOptions> options)
{
    private const string FallbackLocale = "en";

    /// <param name="message">The event.</param>
    /// <param name="select">Chooses the text.</param>
    /// <param name="page">The page that the link opens, or null for a message without a link.</param>
    /// <param name="createToken">Creates the token of the link. It exists in the message only.</param>
    /// <param name="cancellationToken">Stops the attempt.</param>
    public async Task SendAsync(
        OutboxMessage message, Func<AccountMailTexts, MailText> select, string? page,
        Func<UserManager<User>, User, Task<string>>? createToken, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(select);
        var userId = JsonSerializer.Deserialize<AccountEvent>(message.Payload, JsonSerializerOptions.Web)!.UserId;
        var person = await context.MemberProfiles.Where(row => row.UserId == userId && row.Email != null)
            .Select(row => new { row.Email, row.Locale }).SingleOrDefaultAsync(cancellationToken);
        if (person is null)
        {
            // Somebody asked for an address that has no account here.
            return;
        }

        var tenant = await context.Tenants.Select(row => new { row.Slug, row.DefaultLocale })
            .SingleAsync(cancellationToken);
        var texts = AccountMailTexts.All.GetValueOrDefault(person.Locale ?? tenant.DefaultLocale)
            ?? AccountMailTexts.All[FallbackLocale];
        var text = select(texts);
        var body = text.Body;
        if (page is not null && createToken is not null)
        {
            var stamp = await context.Users.Where(row => row.Id == userId).Select(row => row.SecurityStamp)
                .SingleAsync(cancellationToken);
            var user = new User { Id = userId, SecurityStamp = stamp, DisplayName = string.Empty, CreatedAt = default };
            body = body.Replace(
                AccountMailTexts.LinkPlaceholder, CreateLink(page, tenant.Slug, userId, await createToken(users, user)),
                StringComparison.Ordinal);
        }

        await sender.SendAsync(message.Id, person.Email!, text.Subject, body, cancellationToken);
    }

    // Browsers do not send the part behind the hash sign, so the token stays out of server logs and referrers.
    private string CreateLink(string page, string organization, Guid userId, string token)
    {
        var address = options.Value.PublicUrl
            ?? throw new InvalidOperationException("Mail:PublicUrl is not configured.");
        return new Uri(address, page).AbsoluteUri
            + $"#organization={organization}&user={userId}&token={Uri.EscapeDataString(token)}";
    }
}

public sealed class PasswordResetMail(AccountMailer mailer) : IOutboxConsumer
{
    public string Name => "password-reset-mail";

    public string EventType => AccountRecoveryService.ResetRequestedEvent;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => mailer.SendAsync(
        message, texts => texts.PasswordReset, "/reset-password",
        (users, user) => users.GeneratePasswordResetTokenAsync(user), cancellationToken);
}

public sealed class EmailConfirmationMail(AccountMailer mailer) : IOutboxConsumer
{
    public string Name => "email-confirmation-mail";

    public string EventType => AccountRecoveryService.ConfirmationRequestedEvent;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => mailer.SendAsync(
        message, texts => texts.EmailConfirmation, "/verify-email",
        (users, user) => users.GenerateEmailConfirmationTokenAsync(user), cancellationToken);
}

public sealed class SecurityChangedMail(AccountMailer mailer) : IOutboxConsumer
{
    public string Name => "security-changed-mail";

    public string EventType => AccountChanges.ChangedEvent;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        mailer.SendAsync(message, texts => texts.SecurityChanged, null, null, cancellationToken);
}

public sealed class IdentityLinkedMail(AccountMailer mailer) : IOutboxConsumer
{
    public string Name => "identity-linked-mail";

    public string EventType => IdentityLinks.ApprovedEvent;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) =>
        mailer.SendAsync(message, texts => texts.IdentityLinked, null, null, cancellationToken);
}
