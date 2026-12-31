using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ProteoFM.Modules.Assistance;

/// <summary>The sentences of the facts and the words around them, in the languages of the interface (ADR-0085).</summary>
internal static class InsightTexts
{
    /// <summary>Goes up with every change of the words around the facts.</summary>
    public const int PromptVersion = 1;

    private const string ResourceName = "ProteoFM.Modules.Assistance.insight-texts.json";

    /// <summary>What the server is asked for. It stands before the facts.</summary>
    private const string Ask = "ask";

    /// <summary>The sentences by language and key.</summary>
    public static IReadOnlyDictionary<string, Dictionary<string, string>> Languages { get; } = Load();

    /// <summary>A sentence with real values. A name keeps its words and loses its line breaks.</summary>
    public static InsightFact Fact(
        string language, string key, decimal? number = null, string? unit = null, string? subject = null)
    {
        var name = subject is null ? null : OnOneLine(subject);
        var value = number?.ToString("0.########", CultureInfo.GetCultureInfo(language));
        // What a person wrote comes last, so a placeholder in it stays as it is.
        var text = Languages[language][key].Replace("{value}", value, StringComparison.Ordinal)
            .Replace("{unit}", unit, StringComparison.Ordinal).TrimEnd()
            .Replace("{subject}", name, StringComparison.Ordinal);
        return new InsightFact(key, text, number, unit, name);
    }

    /// <summary>Exactly what a server gets.</summary>
    public static string Prompt(string language, IEnumerable<InsightFact> facts) =>
        string.Join('\n', facts.Select(fact => $"- {fact.Text}").Prepend(Languages[language][Ask]));

    private static string OnOneLine(string text)
    {
        var line = new StringBuilder(text.Length);
        foreach (var letter in text)
        {
            line.Append(char.IsControl(letter) || letter is '\u2028' or '\u2029' ? ' ' : letter);
        }

        return line.ToString().Trim();
    }

    private static Dictionary<string, Dictionary<string, string>> Load()
    {
        using var stream = typeof(InsightTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
    }
}
