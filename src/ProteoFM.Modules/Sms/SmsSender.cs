using ProteoFM.Modules.Mail;

namespace ProteoFM.Modules.Sms;

/// <summary>Hands a text message over to whoever delivers it. A provider gets an implementation of its own.</summary>
public interface ISmsSender
{
    /// <param name="id">The same for each attempt, so that a provider can recognize a repeat.</param>
    /// <param name="phone">The receiver in the form E.164. An error text must not repeat it.</param>
    /// <param name="text">The message, which can hold a code. An error text must not repeat it.</param>
    /// <param name="cancellationToken">Stops the attempt.</param>
    Task SendAsync(Guid id, string phone, string text, CancellationToken cancellationToken);
}

/// <summary>The default. A message that was requested before the operator turned the adapter off stays in the outbox.</summary>
public sealed class NoSmsSender : ISmsSender
{
    public Task SendAsync(Guid id, string phone, string text, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Sms:Adapter is not configured.");
}

/// <summary>For development and tests: the mail box shows the message, and nothing leaves the machine.</summary>
public sealed class TestSmsSender(SmtpMailSender mail) : ISmsSender
{
    private const string Subject = "SMS";

    public Task SendAsync(Guid id, string phone, string text, CancellationToken cancellationToken) =>
        mail.SendAsync(id, AddressOf(phone), Subject, text, cancellationToken);

    /// <summary>Nobody can own a name that ends with "test" (RFC 6761).</summary>
    public static string AddressOf(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);
        return $"{phone.TrimStart('+')}@sms.test";
    }
}
