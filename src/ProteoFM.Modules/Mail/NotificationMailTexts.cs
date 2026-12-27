using System.Text.Json;
using ProteoFM.Modules.Notifications;

namespace ProteoFM.Modules.Mail;

/// <summary>The texts of the messages about work in one language.</summary>
/// <param name="Lines">What happened, for each kind. It is the subject and the first sentence.</param>
/// <param name="Body">The message around the line, the same for every kind.</param>
public sealed record NotificationMailTexts(IReadOnlyDictionary<NotificationKind, string> Lines, string Body)
{
    private const string FallbackLocale = "en";
    private const string ResourceName = "ProteoFM.Modules.Mail.notification-mails.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, NotificationMailTexts> All { get; } = Load();

    /// <summary>The texts in a language, or in English when there are none.</summary>
    public static NotificationMailTexts In(string locale) => All.GetValueOrDefault(locale) ?? All[FallbackLocale];

    /// <summary>Writes the message. The title comes from a person, so it goes in last, on one line, and is never searched again.</summary>
    public MailText Write(NotificationKind kind, string number, string title, string link, string organization)
    {
        var line = Lines[kind];
        return new MailText($"{number}: {line}", Fill(line, number, title, link, organization));
    }

    /// <summary>Writes the message about a file that stays closed, a finding or a leave. They have a name and no number.</summary>
    public MailText WriteWithoutNumber(NotificationKind kind, string name, string link, string organization)
    {
        var line = Lines[kind];
        return new MailText(line, Fill(line, "–", name, link, organization));
    }

    private string Fill(string line, string number, string title, string link, string organization) =>
        Body.Replace("{line}", line, StringComparison.Ordinal)
            .Replace("{number}", number, StringComparison.Ordinal)
            .Replace("{link}", link, StringComparison.Ordinal)
            .Replace(AccountMailTexts.OrganizationPlaceholder, organization, StringComparison.Ordinal)
            .Replace("{title}", OnOneLine(title), StringComparison.Ordinal);

    /// <summary>A title with line breaks could look like a part of the message that the system wrote.</summary>
    private static string OnOneLine(string text) => string.Concat(text.Select(
        letter => char.IsControl(letter) || letter is '\u2028' or '\u2029' ? ' ' : letter));

    private static Dictionary<string, NotificationMailTexts> Load()
    {
        using var stream = typeof(NotificationMailTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, NotificationMailTexts>>(
            stream, JsonSerializerOptions.Web)!;
    }
}
