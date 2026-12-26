using System.Text.Json;

namespace ProteoFM.Modules.Sms;

/// <param name="Code">Holds the code that confirms a number.</param>
/// <param name="Invitation">Holds the link of an invitation.</param>
public sealed record SmsTexts(string Code, string Invitation)
{
    public const string CodePlaceholder = "{code}";
    public const string LinkPlaceholder = "{link}";
    public const string OrganizationPlaceholder = "{organization}";
    private const string FallbackLocale = "en";
    private const string ResourceName = "ProteoFM.Modules.Sms.sms-texts.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, SmsTexts> All { get; } = Load();

    /// <summary>The texts in a language, or in English when there are none.</summary>
    public static SmsTexts In(string locale) => All.GetValueOrDefault(locale) ?? All[FallbackLocale];

    public string FillCode(string organization, string code) => Fill(Code, CodePlaceholder, code, organization);

    public string FillInvitation(string organization, string link) =>
        Fill(Invitation, LinkPlaceholder, link, organization);

    // The name comes last, so that a name which looks like a placeholder is not filled.
    private static string Fill(string text, string placeholder, string value, string organization) =>
        text.Replace(placeholder, value, StringComparison.Ordinal)
            .Replace(OrganizationPlaceholder, organization, StringComparison.Ordinal);

    private static Dictionary<string, SmsTexts> Load()
    {
        using var stream = typeof(SmsTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, SmsTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
