using System.Text.Json.Serialization;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Inspections;

public enum PhotoMarkKind
{
    Arrow,
    Line,
    Text,
}

public enum PhotoMarkColor
{
    Red,
    Yellow,
    Blue,
    White,
}

/// <summary>
/// One arrow, line or text on a marked copy of a photo, for people and programs that cannot see the picture. The places are
/// parts of the width and the height of the upright photo.
/// </summary>
/// <param name="X">Where a line begins, or the middle of a text.</param>
/// <param name="ToX">Where a line ends. A text has none.</param>
/// <param name="Words">Only with a text.</param>
public sealed record PhotoMark(
    [property: JsonRequired] PhotoMarkKind Kind, [property: JsonRequired] PhotoMarkColor Color,
    [property: JsonRequired] double X, [property: JsonRequired] double Y, double? ToX = null, double? ToY = null,
    string? Words = null)
{
    /// <summary>More marks than this hide the photo.</summary>
    internal const int Most = 100;

    internal const int LongestWords = 60;

    internal bool IsSound => Enum.IsDefined(Kind) && Enum.IsDefined(Color) && IsInside(X) && IsInside(Y)
        && (Kind == PhotoMarkKind.Text
            ? ToX is null && ToY is null && !string.IsNullOrWhiteSpace(Words) && FieldChecks.CanBeStored(Words)
                && Words.EnumerateRunes().Count() <= LongestWords
            : ToX is { } x && ToY is { } y && IsInside(x) && IsInside(y) && Words is null);

    private static bool IsInside(double part) => part is >= 0 and <= 1;
}
