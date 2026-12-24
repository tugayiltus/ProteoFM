namespace ProteoFM.Modules.Data;

/// <summary>Builds the pattern for a search. Wildcards in the search text stand for themselves.</summary>
internal static class SearchPattern
{
    public const string Escape = "\\";

    public static string Containing(string text)
    {
        var literal = text.Trim().Replace(Escape, @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);
        return $"%{literal}%";
    }
}
