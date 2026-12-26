namespace ProteoFM.Modules.Data;

/// <summary>
/// Builds the pattern for a search. Wildcards in the search text stand for themselves. The database takes I and İ as
/// capitals of i. Turkish writes the capital of ı as I too, so both sides of a search replace ı by i.
/// </summary>
internal static class SearchPattern
{
    public const string Escape = "\\";

    public static string Containing(string text) =>
        $"%{Exactly(text.Trim()).Replace('ı', 'i')}%";

    /// <summary>Matches the whole text, without regard to upper and lower case.</summary>
    public static string Exactly(string text) =>
        text.Replace(Escape, @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);
}
