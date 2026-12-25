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

    /// <summary>Writes the message. The title comes from a person, so it goes in last and is never searched again.</summary>
    public MailText Write(NotificationKind kind, string number, string title, string link, string organization)
    {
        var line = Lines[kind];
        return new MailText(
            $"{number}: {line}",
            Body.Replace("{line}", line, StringComparison.Ordinal)
                .Replace("{number}", number, StringComparison.Ordinal)
                .Replace("{link}", link, StringComparison.Ordinal)
                .Replace(AccountMailTexts.OrganizationPlaceholder, organization, StringComparison.Ordinal)
                .Replace("{title}", title, StringComparison.Ordinal));
    }

    private static Dictionary<string, NotificationMailTexts> Load()
    {
        using var stream = typeof(NotificationMailTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, NotificationMailTexts>>(
            stream, JsonSerializerOptions.Web)!;
    }
}
