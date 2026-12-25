using System.Text.Json;

namespace ProteoFM.Modules.Mail;

public sealed record MailText(string Subject, string Body);

public sealed record AccountMailTexts(
    MailText PasswordReset, MailText EmailConfirmation, MailText SecurityChanged, MailText IdentityLinked,
    MailText Invitation)
{
    public const string LinkPlaceholder = "{link}";
    public const string OrganizationPlaceholder = "{organization}";
    private const string FallbackLocale = "en";
    private const string ResourceName = "ProteoFM.Modules.Mail.account-mails.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, AccountMailTexts> All { get; } = Load();

    /// <summary>The texts in a language, or in English when there are none.</summary>
    public static AccountMailTexts In(string locale) => All.GetValueOrDefault(locale) ?? All[FallbackLocale];

    private static Dictionary<string, AccountMailTexts> Load()
    {
        using var stream = typeof(AccountMailTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, AccountMailTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
