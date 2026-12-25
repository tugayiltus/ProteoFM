namespace ProteoFM.Modules.Data;

/// <summary>Builds the pattern for a search. Wildcards in the search text stand for themselves.</summary>
internal static class SearchPattern
{
    public const string Escape = "\\";

    public static string Containing(string text) => $"%{Exactly(text.Trim())}%";

    /// <summary>Matches the whole text, without regard to upper and lower case.</summary>
    public static string Exactly(string text) =>
        text.Replace(Escape, @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);
}
