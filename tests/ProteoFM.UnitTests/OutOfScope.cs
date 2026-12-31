using System.Text.Json;
using System.Text.RegularExpressions;

namespace ProteoFM.UnitTests;

/// <summary>
/// Finds names that belong to an area that the product leaves out (ADR-0082). <c>tests/out-of-scope.json</c> holds the words
/// of each area; the tests of the web client read the same file.
/// </summary>
internal static partial class OutOfScope
{
    private static readonly Dictionary<string, string[]> Areas = JsonSerializer.Deserialize<Dictionary<string, string[]>>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "out-of-scope.json")))!;

    /// <summary>The names that say one of the words, each with its area. The plural with an "s" counts as the same word.</summary>
    public static List<string> Find(IEnumerable<string> names) =>
        [.. names.Distinct().SelectMany(name => AreasOf(name).Select(area => $"{name}: {area}"))];

    private static IEnumerable<string> AreasOf(string name)
    {
        // Whole words only: "small" is no mall.
        var words = $" {string.Join(' ', Word().Matches(name).Select(match => match.Value.ToLowerInvariant()))} ";
        return Areas.Where(area => area.Value.Any(term =>
                words.Contains($" {term} ", StringComparison.Ordinal) || words.Contains($" {term}s ", StringComparison.Ordinal)))
            .Select(area => area.Key);
    }

    [GeneratedRegex("[A-Z]+(?![a-z])|[A-Z]?[a-z]+")]
    private static partial Regex Word();
}
