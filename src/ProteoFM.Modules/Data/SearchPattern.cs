namespace ProteoFM.Modules.Data;

/// <summary>
/// Builds the pattern for a search. Wildcards in the search text stand for themselves. The database takes I, with
/// and without a dot, as a capital of i. Turkish has a small i without a dot too, so both sides of a search replace it.
/// </summary>
internal static class SearchPattern
{
    public const string Escape = "\\";

    /// <summary>The small i without a dot.</summary>
    public const string DotlessI = "\u0131";

    public static string Containing(string text) =>
        $"%{Exactly(text.Trim()).Replace(DotlessI, "i", StringComparison.Ordinal)}%";

    /// <summary>Matches the whole text, without regard to upper and lower case.</summary>
    public static string Exactly(string text) =>
        text.Replace(Escape, @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);
}
