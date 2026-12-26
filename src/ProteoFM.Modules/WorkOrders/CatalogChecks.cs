using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What categories and services have in common.</summary>
internal static class CatalogChecks
{
    private const int LargestPosition = 100_000;

    /// <summary>Notes an error when the name of a symbol is not made of small letters, digits and hyphens.</summary>
    public static void CheckIcon(this Dictionary<string, string[]> errors, string? icon)
    {
        if (icon is not null && (icon.Length is 0 or > Lengths.Code
            || icon.Any(letter => letter != '-' && !char.IsAsciiLetterLower(letter) && !char.IsAsciiDigit(letter))))
        {
            errors["icon"] = ["not_supported"];
        }
    }

    public static void CheckPosition(this Dictionary<string, string[]> errors, int position)
    {
        if (position is < 0 or > LargestPosition)
        {
            errors["position"] = ["not_supported"];
        }
    }

    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
