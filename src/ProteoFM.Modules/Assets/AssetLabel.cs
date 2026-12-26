using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assets;

/// <summary>What a label belongs to.</summary>
public enum LabelKind
{
    Asset,
    Location,
}

/// <summary>What the labels of assets and locations have in common.</summary>
internal interface IPrintedLabel
{
    Guid Id { get; }

    LabelKind Kind { get; }

    /// <summary>The asset or the location. A facility is a location too.</summary>
    Guid TargetId { get; }

    string Code { get; }

    DateTimeOffset CreatedAt { get; }

    DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>
/// A printed code that leads to an asset. It is no secret and gives no right. An asset has at most one valid label, and
/// a revoked one stays, so that its code is refused and never given again.
/// </summary>
public sealed class AssetLabel : ITenantOwned, IPrintedLabel
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required string Code { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? RevokedAt { get; set; }

    LabelKind IPrintedLabel.Kind => LabelKind.Asset;

    Guid IPrintedLabel.TargetId => AssetId;
}

/// <summary>The code of a label. People also read it and type it.</summary>
internal static class LabelCode
{
    public const int Length = 10;
    private const int GroupLength = Length / 2;

    // Without 0, 1, I and O, which look like each other on a worn label.
    private const string Letters = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    public static string Create() => RandomNumberGenerator.GetString(Letters, Length);

    /// <summary>Reads what a person typed: in any case, with or without spaces and hyphens.</summary>
    public static string Read(string typed) =>
        string.Concat(typed.Where(letter => letter != '-' && !char.IsWhiteSpace(letter))).ToUpperInvariant();

    /// <summary>In two groups, which are easier to read aloud and to type.</summary>
    public static string Format(string code) => $"{code[..GroupLength]} {code[GroupLength..]}";
}

/// <summary>Draws the label for printing: the QR code, the code to type and the code of the asset or location.</summary>
internal static class LabelDrawing
{
    private const int Width = 200;
    private const int Height = 246;
    private const int CodeLine = 214;
    private const int TargetLine = 234;
    private const int CodeSize = 20;
    private const int TargetSize = 14;
    private const int LongestTargetText = 24;
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    public static string Draw(string address, string code, string targetCode)
    {
        var qrCode = XElement.Parse(QrDrawing.ToSvg(address));
        qrCode.SetAttributeValue("width", Width);
        qrCode.SetAttributeValue("height", Width);
        var target = targetCode.Length > LongestTargetText ? $"{targetCode[..(LongestTargetText - 1)]}…" : targetCode;

        // The elements write the texts, so nothing in a name can become a part of the drawing.
        return new XElement(
            Svg + "svg",
            new XAttribute("viewBox", string.Create(CultureInfo.InvariantCulture, $"0 0 {Width} {Height}")),
            new XElement(Svg + "desc", address),
            new XElement(
                Svg + "rect", new XAttribute("width", Width), new XAttribute("height", Height),
                new XAttribute("fill", "#ffffff")),
            qrCode,
            Line(LabelCode.Format(code), CodeLine, CodeSize, "monospace"),
            Line(target, TargetLine, TargetSize, "sans-serif")).ToString(SaveOptions.DisableFormatting);
    }

    private static XElement Line(string text, int y, int size, string font) => new(
        Svg + "text", new XAttribute("x", Width / 2), new XAttribute("y", y), new XAttribute("font-size", size),
        new XAttribute("font-family", font), new XAttribute("text-anchor", "middle"), new XAttribute("fill", "#000000"),
        text);
}
