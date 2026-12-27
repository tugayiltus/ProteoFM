using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ProteoFM.Modules.Translations;

/// <summary>
/// Takes out of a text what no translation may change: numbers with their units, codes, addresses, names and the terms of
/// the glossary. Each becomes a mark such as <c>[0]</c>. A translation counts only when it has exactly the same ones again.
/// </summary>
public sealed class ProtectedText
{
    private const string Unit =
        @"%|‰|°[CF]\b|°|m³/h\b|[cdkmnµμ]?m[²³]"
        + @"|(?:l/s|l/min|m/s|K|pH|m?bar[ag]?|[hkM]?Pa|psi|[cdkmnµμ]?m|[mnµμ]?s|min|h|[mkµμ]?g|t|[cdm]?[lL]|[mkMG]?W|[kM]?Wh|[mk]?V"
        + @"|k?VA|[mk]?A|[kM]?Ω|[kMG]?Hz|k?Nm?|dB|lx|lm|rpm|ppm|[kMG]B)\b";

    // Addresses, whatever has a digit in it with its sign, units that stand alone, and capital letters in groups such as
    // MCC-A. A digit is every sign that counts, also ½ and ².
    // It never backtracks, because people write the texts.
    private static readonly Regex Fixed = new(
        @"https?://\S+|[^\s@]+@[^\s@]+\.[^\s@]+"
        + @"|(?:[-−–+±~≈≠≤≥<>=]+\s?)?[.,]?(?:[\p{L}\p{N}]+[-/_])*[\p{L}\p{N}]*\p{N}[\p{L}\p{N}]*"
        + @"(?:[-/_][\p{L}\p{N}]+|[.,:]\p{N}[\p{L}\p{N}]*)*(?:\s?(?:" + Unit + "))?"
        + @"|\b(?:[hkM]Pa|psi|pH|kWh?|kVA|rpm|ppm|dB|k?Hz|Nm)\b|°[CF]\b"
        + @"|\b[A-Z]{2,}(?:-[A-Z]+)+\b",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private static readonly Regex Mark = new(
        @"\[\s*(\d+)\s*\]", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private readonly List<string> kept = [];
    private readonly List<string> names;
    private readonly List<string> targets;
    private readonly List<string> values;

    /// <param name="text">The text of a person.</param>
    /// <param name="names">Names that stay as they are, compared exactly.</param>
    /// <param name="terms">Terms of the glossary with the word that stands for them, in any case.</param>
    public ProtectedText(string text, IEnumerable<string> names, IEnumerable<KeyValuePair<string, string>> terms)
    {
        this.names = [.. names];
        var present = terms.Where(term => FindWords(text, term.Key, StringComparison.OrdinalIgnoreCase).Any()).ToList();
        targets = [.. present.SelectMany(term => FindWords(text, term.Key, StringComparison.OrdinalIgnoreCase)
            .Select(_ => term.Value))];
        values = ReadValues(text, present.Select(term => term.Key));
        var spans = FindValues(text)
            .Concat(present.SelectMany(term => FindWords(text, term.Key, StringComparison.OrdinalIgnoreCase)
                .Select(found => new Span(found.Start, found.End, term.Value))))
            .OrderBy(span => span.Start).ThenByDescending(span => span.End);
        var masked = new StringBuilder();
        var last = 0;
        foreach (var span in Merge(spans))
        {
            masked.Append(text, last, span.Start - last)
                .Append(CultureInfo.InvariantCulture, $"[{kept.Count}]");
            kept.Add(span.Target ?? text[span.Start..span.End]);
            last = span.End;
        }

        Masked = masked.Append(text, last, text.Length - last).ToString();
    }

    /// <summary>The text for the provider. Its only digits are those of the marks.</summary>
    public string Masked { get; }

    /// <summary>Whether there is a word for the provider at all.</summary>
    public bool HasWords => Mark.Replace(Masked, string.Empty).Any(char.IsLetter);

    /// <summary>
    /// Puts everything back, or returns null when the translation lost, repeated, invented or changed something. The whole
    /// text is compared again, because a sign beside a mark also changes a number.
    /// </summary>
    public string? Restore(string translated)
    {
        var marks = Mark.Matches(translated);
        var numbers = marks.Select(match => int.TryParse(
            match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1).ToList();
        if (!numbers.Order().SequenceEqual(Enumerable.Range(0, kept.Count)))
        {
            return null;
        }

        var restored = Mark.Replace(
            translated, match => kept[int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture)]);
        return StandsIn(restored) ? restored : null;
    }

    /// <summary>
    /// Whether a text has exactly the protected values of the original, each as often, in any order. They are read out of both
    /// texts in the same way. A person may inflect a term of the glossary, so those are not compared.
    /// </summary>
    public bool StandsIn(string text)
    {
        var found = ReadValues(text, targets);
        // The word of the glossary can be a code itself.
        foreach (var target in targets.Where(target => Count(found, target) > Count(values, target)))
        {
            found.Remove(target);
        }

        return found.SequenceEqual(values);

        static int Count(List<string> texts, string text) => texts.Count(other => other == text);
    }

    /// <summary>The values of a text in a fixed order. What stands inside a longer term belongs to the term.</summary>
    private List<string> ReadValues(string text, IEnumerable<string> terms)
    {
        var words = terms.SelectMany(term => FindWords(text, term, StringComparison.OrdinalIgnoreCase)).ToList();
        var found = FindValues(text)
            .Where(span => !words.Exists(word => word.Start <= span.Start && word.End >= span.End
                && word.End - word.Start > span.End - span.Start))
            .OrderBy(span => span.Start).ThenByDescending(span => span.End);
        return [.. Merge(found).Select(span => text[span.Start..span.End]).Order(StringComparer.Ordinal)];
    }

    private IEnumerable<Span> FindValues(string text) =>
        Fixed.Matches(text).Select(match => new Span(match.Index, match.Index + match.Length, null))
            .Concat(names.SelectMany(name => FindWords(text, name, StringComparison.Ordinal))
                .Select(found => new Span(found.Start, found.End, null)));

    /// <summary>Two parts that touch the same letters become one that stays as it is.</summary>
    private static List<Span> Merge(IEnumerable<Span> spans)
    {
        List<Span> merged = [];
        foreach (var span in spans)
        {
            if (merged.Count > 0 && span.Start < merged[^1].End)
            {
                var before = merged[^1];
                var isInside = span.End <= before.End;
                merged[^1] = isInside && before.Target is not null
                    ? before
                    : new Span(before.Start, Math.Max(before.End, span.End), null);
            }
            else
            {
                merged.Add(span);
            }
        }

        return merged;
    }

    private static IEnumerable<(int Start, int End)> FindWords(string text, string word, StringComparison comparison)
    {
        for (var start = text.IndexOf(word, comparison); start >= 0 && word.Length > 0;)
        {
            var end = start + word.Length;
            var isWord = (start == 0 || !char.IsLetterOrDigit(text[start - 1]) || !char.IsLetterOrDigit(word[0]))
                && (end == text.Length || !char.IsLetterOrDigit(text[end]) || !char.IsLetterOrDigit(word[^1]));
            if (isWord)
            {
                yield return (start, end);
            }

            var next = isWord ? end : start + 1;
            start = next < text.Length ? text.IndexOf(word, next, comparison) : -1;
        }
    }

    private readonly record struct Span(int Start, int End, string? Target);
}
