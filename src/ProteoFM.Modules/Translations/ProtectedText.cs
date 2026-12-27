using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ProteoFM.Modules.Translations;

/// <summary>
/// Takes out of a text what no translation may change: numbers with their units, codes, addresses, names and the terms of
/// the glossary. Each becomes a mark such as <c>[0]</c>. A translation counts only when every mark is in it once.
/// </summary>
public sealed class ProtectedText
{
    private const string Unit =
        @"%|‰|°[CF]\b|°|m³/h\b|[cdkmnµ]?m[²³]"
        + @"|(?:l/s|l/min|m/s|K|pH|m?bar|[hkM]?Pa|psi|[cdkmnµ]?m|[mnµ]?s|min|h|[mk]?g|t|[cdm]?[lL]|[mkMG]?W|[kM]?Wh|[mk]?V"
        + @"|k?VA|[mk]?A|[kMG]?Hz|k?Nm?|dB|lx|lm|rpm|ppm|[kMG]B)\b";

    // Addresses, whatever has a digit in it, units that stand alone, and capital letters in groups such as MCC-A.
    // It never backtracks, because people write the texts.
    private static readonly Regex Fixed = new(
        @"https?://\S+|[^\s@]+@[^\s@]+\.[^\s@]+"
        + @"|(?:[-+±≤≥<>]\s?)?(?:[\p{L}\p{Nd}]+[-/_])*[\p{L}\p{Nd}]*\p{Nd}[\p{L}\p{Nd}]*"
        + @"(?:[-/_][\p{L}\p{Nd}]+|[.,:]\p{Nd}[\p{L}\p{Nd}]*)*(?:\s?(?:" + Unit + "))?"
        + @"|\b(?:[hkM]Pa|psi|pH|kWh?|kVA|rpm|ppm|dB|k?Hz|Nm)\b|°[CF]\b"
        + @"|\b[A-Z]{2,}(?:-[A-Z]+)+\b",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private static readonly Regex Mark = new(
        @"\[\s*(\d+)\s*\]", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private readonly List<(string Text, bool IsTerm)> kept = [];

    /// <param name="text">The text of a person.</param>
    /// <param name="names">Names that stay as they are, compared exactly.</param>
    /// <param name="terms">Terms of the glossary with the word that stands for them, in any case.</param>
    public ProtectedText(string text, IEnumerable<string> names, IEnumerable<KeyValuePair<string, string>> terms)
    {
        var spans = Fixed.Matches(text).Select(match => new Span(match.Index, match.Index + match.Length, null))
            .Concat(names.SelectMany(name => FindWords(text, name, StringComparison.Ordinal))
                .Select(found => new Span(found.Start, found.End, null)))
            .Concat(terms.SelectMany(term => FindWords(text, term.Key, StringComparison.OrdinalIgnoreCase)
                .Select(found => new Span(found.Start, found.End, term.Value))))
            .OrderBy(span => span.Start).ThenByDescending(span => span.End);
        var masked = new StringBuilder();
        var last = 0;
        foreach (var span in Merge(spans))
        {
            masked.Append(text, last, span.Start - last)
                .Append(CultureInfo.InvariantCulture, $"[{kept.Count}]");
            kept.Add((span.Target ?? text[span.Start..span.End], span.Target is not null));
            last = span.End;
        }

        Masked = masked.Append(text, last, text.Length - last).ToString();
    }

    /// <summary>The text for the provider. Its only digits are those of the marks.</summary>
    public string Masked { get; }

    /// <summary>Whether there is a word for the provider at all.</summary>
    public bool HasWords => Mark.Replace(Masked, string.Empty).Any(char.IsLetter);

    /// <summary>Puts everything back, or returns null when the translation lost, repeated or invented something.</summary>
    public string? Restore(string translated)
    {
        var marks = Mark.Matches(translated);
        var numbers = marks.Select(match => int.TryParse(
            match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : -1).ToList();
        return numbers.Count == kept.Count
            && numbers.Order().SequenceEqual(Enumerable.Range(0, kept.Count))
            && !Mark.Replace(translated, string.Empty).Any(char.IsDigit)
            ? Mark.Replace(translated, match => kept[int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture)].Text)
            : null;
    }

    /// <summary>
    /// Whether a text that a person wrote still has everything as often as the original. A person may inflect a term of the
    /// glossary, so those are not compared.
    /// </summary>
    public bool StandsIn(string text) => kept.Where(part => !part.IsTerm).GroupBy(part => part.Text, StringComparer.Ordinal)
        .All(part => FindWords(text, part.Key, StringComparison.Ordinal).Count() >= part.Count());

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
