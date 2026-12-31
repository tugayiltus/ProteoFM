using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <summary>Reads the answer of a server that was asked for possible explanations (ADR-0085).</summary>
public static partial class InsightReading
{
    /// <summary>The only field that counts. Everything else in the answer is ignored.</summary>
    public const string Field = "explanation";

    public const int MostExplanations = 5;

    /// <summary>All of them together fit into the text of a note.</summary>
    public const int LongestExplanation = 700;

    /// <returns>Nothing when the answer has no explanation.</returns>
    public static IReadOnlyList<string> Read(DraftAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return
        [
            .. (answer.Fields ?? []).Where(field => field?.Name == Field && !string.IsNullOrWhiteSpace(field.Value))
                .Select(field => FieldChecks.Cut(field!.Value!.Trim(), LongestExplanation)).Take(MostExplanations),
        ];
    }

    /// <summary>
    /// Tells whether every number in the text is a value of a fact. A name from the source can have digits in it, so it may
    /// be repeated as it is. A number that can be read in two ways counts when one of them is a fact.
    /// </summary>
    public static bool HasOnlyKnownNumbers(string text, IReadOnlyCollection<InsightFact> facts)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rest = text.Normalize(NormalizationForm.FormC);
        foreach (var name in facts.SelectMany(fact => new[] { fact.Subject, fact.Unit }).OfType<string>()
            .Where(name => name.Any(char.IsLetter) || IsoDays().IsMatch(name))
            .OrderByDescending(name => name.Length))
        {
            rest = rest.Replace(name.Normalize(NormalizationForm.FormC), " ", StringComparison.OrdinalIgnoreCase);
        }

        var known = facts.Select(fact => fact.Number).OfType<decimal>().ToHashSet();
        return Numbers().Matches(rest).All(match => ValuesOf(match.Value).Any(known.Contains))
            && !Numbers().Replace(rest, " ").Any(char.IsNumber);
    }

    private static IEnumerable<decimal> ValuesOf(string number)
    {
        var plain = number.Replace('\u2212', '-');
        foreach (var (point, group) in new[] { (".", ","), (",", ".") })
        {
            var parts = plain.Split(point);
            var groups = parts[0].TrimStart('-').Split(group);
            var isGrouped = groups.Length == 1
                || (groups[0].Length is > 0 and <= 3 && groups.Skip(1).All(part => part.Length == 3));
            if (parts.Length <= 2 && isGrouped
                && decimal.TryParse(
                    parts[0].Replace(group, "", StringComparison.Ordinal) + (parts.Length == 2 ? $".{parts[1]}" : ""),
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                    out var value))
            {
                yield return value;
            }
        }
    }

    /// <summary>A line between two numbers is no minus.</summary>
    [GeneratedRegex(@"(?:(?<![\p{L}\p{N}])[-\u2212])?[0-9]+(?:[.,][0-9]+)*")]
    private static partial Regex Numbers();

    /// <summary>The days of a period.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2} \u2013 \d{4}-\d{2}-\d{2}$")]
    private static partial Regex IsoDays();
}
