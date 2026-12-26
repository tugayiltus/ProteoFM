using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ProteoFM.Modules.Mail;

/// <summary>A file that goes with a message.</summary>
public sealed record MailAttachment(string Name, string ContentType, byte[] Content);

/// <summary>Sends plain text over SMTP, with a file when there is one.</summary>
public sealed class SmtpMailSender(IOptions<MailOptions> options)
{
    // Shorter than the lease of an outbox event, so that a silent server does not cause a second message.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <param name="id">Identifies the message. A repeat has the same Message-ID, which mail servers can recognize.</param>
    /// <param name="recipient">The address of the person.</param>
    /// <param name="subject">The subject line.</param>
    /// <param name="text">The body.</param>
    /// <param name="cancellationToken">Stops the attempt.</param>
    public Task SendAsync(Guid id, string recipient, MailText text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        return SendAsync(id, recipient, text.Subject, text.Body, cancellationToken);
    }

    public Task SendAsync(
        Guid id, string recipient, string subject, string text, CancellationToken cancellationToken) =>
        DeliverAsync(id, recipient, subject, new TextPart("plain") { Text = text }, cancellationToken);

    public Task SendAsync(
        Guid id, string recipient, MailText text, MailAttachment attachment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(attachment);
        var body = new BodyBuilder { TextBody = text.Body };
        body.Attachments.Add(attachment.Name, attachment.Content, ContentType.Parse(attachment.ContentType));
        return DeliverAsync(id, recipient, text.Subject, body.ToMessageBody(), cancellationToken);
    }

    private async Task DeliverAsync(
        Guid id, string recipient, string subject, MimeEntity body, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.Host is null || settings.From is null)
        {
            throw new InvalidOperationException("Mail:Host and Mail:From are not configured.");
        }

        if (settings is { UserName: not null, Security: MailSecurity.None })
        {
            throw new InvalidOperationException("Mail credentials need an encrypted connection.");
        }

        var sender = new MailboxAddress(Brand.Name, settings.From);
        using var message = new MimeMessage();
        message.From.Add(sender);
        message.To.Add(new MailboxAddress(null, recipient));
        message.Subject = subject;
        message.MessageId = $"{id}@{sender.Domain}";
        message.Headers.Add(HeaderId.AutoSubmitted, "auto-generated");
        message.Body = body;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Patience);
        using var client = new SmtpClient();
        try
        {
            // Neither of the first two falls back to a plain connection.
            await client.ConnectAsync(settings.Host, settings.Port, settings.Security switch
            {
                MailSecurity.StartTls => SecureSocketOptions.StartTls,
                MailSecurity.Tls => SecureSocketOptions.SslOnConnect,
                _ => SecureSocketOptions.None,
            }, timeout.Token);
        }
        catch (Exception error) when (error is NotSupportedException or SslHandshakeException)
        {
            throw new MailEncryptionException(error);
        }

        if (settings.UserName is not null)
        {
            await client.AuthenticateAsync(settings.UserName, settings.Password ?? string.Empty, timeout.Token);
        }

        await client.SendAsync(new SmtpSendRequest(message), timeout.Token);
        await client.DisconnectAsync(quit: true, timeout.Token);
    }
}
