using System.Text.Json;

namespace ProteoFM.Modules.Mail;

public sealed record MailText(string Subject, string Body);

public sealed record AccountMailTexts(
    MailText PasswordReset, MailText EmailConfirmation, MailText SecurityChanged, MailText IdentityLinked)
{
    public const string LinkPlaceholder = "{link}";
    private const string ResourceName = "ProteoFM.Modules.Mail.account-mails.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, AccountMailTexts> All { get; } = Load();

    private static Dictionary<string, AccountMailTexts> Load()
    {
        using var stream = typeof(AccountMailTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, AccountMailTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
