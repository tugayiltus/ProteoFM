using System.Text.Json;

namespace ProteoFM.Modules.Mail;

public sealed record MailText(string Subject, string Body)
{
    /// <summary>Puts the name of the organization and a link in.</summary>
    public MailText Fill(string organization, string link) => new(
        Subject.Replace(AccountMailTexts.OrganizationPlaceholder, organization, StringComparison.Ordinal),
        Body.Replace(AccountMailTexts.LinkPlaceholder, link, StringComparison.Ordinal)
            .Replace(AccountMailTexts.OrganizationPlaceholder, organization, StringComparison.Ordinal));
}

public sealed record AccountMailTexts(
    MailText PasswordReset, MailText EmailConfirmation, MailText SecurityChanged, MailText IdentityLinked,
    MailText Invitation, MailText JoinProof, MailText JoinApproved, MailText Registration,
    MailText AdministrationReceived, MailText PersonalDataDecided)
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
