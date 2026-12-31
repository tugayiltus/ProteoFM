using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Locations;

namespace ProteoFM.Modules.Assistance;

/// <param name="Place">The names from the site down to the place of the asset. They tell two of the same name apart.</param>
/// <param name="Confidence">From 0 to 1.</param>
public sealed record AssetMatch(
    Guid Id, string Code, string Name, IReadOnlyList<LocationStep> Place, double Confidence);

/// <param name="Found">The best ones first.</param>
/// <param name="Certain">The one that the words name clearly, when there is exactly one.</param>
internal sealed record AssetMatches(IReadOnlyList<AssetMatch> Found, AssetMatch? Certain)
{
    public static readonly AssetMatches None = new([], null);

    /// <summary>The words could mean one of them, so a person has to say which.</summary>
    public bool NeedsChoice => Certain is null && Found.Count > 0;
}

/// <summary>
/// Looks for the asset that a text names. It knows only the assets of one site of the organization, and no server outside
/// takes part in it.
/// </summary>
public sealed partial class AssetMatcher(ProteoDbContext context, LocationReader locations)
{
    /// <summary>From here on one hit counts without a question.</summary>
    public const double Certain = 0.8;

    private const double WholeCode = 0.95;
    private const double WholeName = 0.9;
    private const double Partly = 0.5;
    private const int ShortestCode = 3;
    private const int ShortestWord = 4;
    private const int MostWords = 20;
    private const int MostRead = 50;
    private const int MostShown = 10;

    /// <param name="facilityId">The site.</param>
    /// <param name="text">The words of the source.</param>
    /// <param name="label">What a server thinks that the asset is called.</param>
    /// <param name="labelConfidence">How sure it is.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    internal async Task<AssetMatches> FindAsync(
        Guid facilityId, string text, string? label, double labelConfidence, CancellationToken cancellationToken)
    {
        var folded = Fold(label is null ? text : $"{text}\n{label}");
        var patterns = Words().Matches(folded).Select(word => word.Value).Where(word => word.Length >= ShortestWord)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MostWords).Select(word => $"%{word}%").ToArray();
        var printed = PrintedCodes(folded);
        var assets = await context.Assets.AsNoTracking()
            .Where(asset => asset.FacilityId == facilityId && asset.IsActive && asset.SampleSetId == null)
            .Select(asset => new
            {
                asset.Id,
                asset.Code,
                asset.Name,
                asset.LocationId,
                IsNamed =
                    EF.Functions.ILike(
                        folded,
                        "%" + asset.Name.Replace(SearchPattern.DotlessI, "i").Replace("\\", "\\\\").Replace("%", "\\%")
                            .Replace("_", "\\_") + "%",
                        SearchPattern.Escape)
                    || EF.Functions.ILike(
                        folded,
                        "%" + asset.Code.Replace(SearchPattern.DotlessI, "i").Replace("\\", "\\\\").Replace("%", "\\%")
                            .Replace("_", "\\_") + "%",
                        SearchPattern.Escape),
                IsClose = patterns.Any(
                    pattern => EF.Functions.ILike(asset.Name.Replace(SearchPattern.DotlessI, "i"), pattern)),
                Printed = context.AssetLabels
                    .Where(row => row.AssetId == asset.Id && row.RevokedAt == null && printed.Contains(row.Code))
                    .Select(row => row.Code).OrderBy(code => code).FirstOrDefault(),
            })
            .Where(asset => asset.IsNamed || asset.IsClose || asset.Printed != null)
            .OrderByDescending(asset => asset.Printed != null).ThenByDescending(asset => asset.IsNamed).ThenBy(asset => asset.Name).ThenBy(asset => asset.Id).Take(MostRead)
            .ToListAsync(cancellationToken);
        var ownCodes = PrintedCodes(Fold(text));
        var scored = assets
            .Select(asset => new
            {
                Asset = asset,
                Score = Math.Max(
                    Score(asset.Code, asset.Name, text, label, labelConfidence),
                    ScoreOfPrinted(asset.Printed, ownCodes, labelConfidence)),
            })
            .OrderByDescending(row => row.Score).ThenBy(row => row.Asset.Name, StringComparer.Ordinal)
            .ThenBy(row => row.Asset.Id).Take(MostShown).ToList();
        if (scored.Count == 0)
        {
            return AssetMatches.None;
        }

        var places = await locations.PathAsync(
            [.. scored.Select(row => row.Asset.LocationId ?? facilityId).Distinct()], cancellationToken);
        var found = scored.Select(row => new AssetMatch(
            row.Asset.Id, row.Asset.Code, row.Asset.Name,
            places.GetValueOrDefault(row.Asset.LocationId ?? facilityId) ?? [], row.Score)).ToList();
        var certain = found.Where(match => match.Confidence >= Certain).ToList();
        return new AssetMatches(found, certain.Count == 1 ? certain[0] : null);
    }

    /// <summary>
    /// Whether the name that a server read from a picture can mean this asset: one of the two names holds the other as whole
    /// words, or it is the number or a printed label of the asset.
    /// </summary>
    internal async Task<bool> FitsAsync(Guid assetId, string label, CancellationToken cancellationToken)
    {
        var folded = Fold(label).Trim();
        var asset = await context.Assets.AsNoTracking().Where(found => found.Id == assetId)
            .Select(found => new { found.Code, found.Name }).SingleOrDefaultAsync(cancellationToken);
        if (asset is null)
        {
            return false;
        }

        var printed = PrintedCodes(folded);
        return HasWhole(Fold(asset.Name), folded) || HasWhole(folded, Fold(asset.Name)) || HasWhole(folded, Fold(asset.Code))
            || await context.AssetLabels.AnyAsync(
                row => row.AssetId == assetId && row.RevokedAt == null && printed.Contains(row.Code), cancellationToken);
    }

    /// <summary>The matches with an asset that stands in the report, so that a person can choose it too.</summary>
    internal async Task<AssetMatches> WithAsync(
        AssetMatches assets, Guid facilityId, Guid assetId, CancellationToken cancellationToken) =>
        assets.Found.Any(match => match.Id == assetId)
            || await ReadAsync(facilityId, assetId, confidence: 1, cancellationToken) is not { } reported
            ? assets
            : new AssetMatches([reported, .. assets.Found], assets.Certain);

    /// <summary>One asset of the site that was chosen without a search.</summary>
    internal async Task<AssetMatch?> ReadAsync(
        Guid facilityId, Guid assetId, double confidence, CancellationToken cancellationToken)
    {
        var asset = await context.Assets.AsNoTracking()
            .Where(found => found.Id == assetId && found.FacilityId == facilityId)
            .Select(found => new { found.Code, found.Name, found.LocationId }).SingleOrDefaultAsync(cancellationToken);
        if (asset is null)
        {
            return null;
        }

        var placeId = asset.LocationId ?? facilityId;
        var places = await locations.PathAsync([placeId], cancellationToken);
        return new AssetMatch(assetId, asset.Code, asset.Name, places.GetValueOrDefault(placeId) ?? [], confidence);
    }

    /// <summary>How well the words fit one asset. A name inside a longer word or number is only a hint.</summary>
    public static double Score(string code, string name, string text, string? label, double labelConfidence)
    {
        var words = Fold(text);
        var score = Partly;
        if (HasWhole(words, Fold(name)))
        {
            score = WholeName;
        }

        // A short number stands in many texts and means something else there.
        if ((code.Length >= ShortestCode || code.Any(char.IsLetter)) && HasWhole(words, Fold(code)))
        {
            score = WholeCode;
        }

        return label is not null && (IsSame(label, name) || IsSame(label, code))
            ? Math.Max(score, Math.Min(WholeName, labelConfidence))
            : score;
    }

    /// <summary>A code from the words is clear. One that only the server read counts as much as the server is sure.</summary>
    private static double ScoreOfPrinted(string? code, string[] ownCodes, double labelConfidence)
    {
        if (code is null)
        {
            return 0;
        }

        return ownCodes.Contains(code, StringComparer.Ordinal) ? WholeCode : Math.Min(WholeName, labelConfidence);
    }

    /// <summary>What can be the code of a printed label, in one piece or in the two groups of the label.</summary>
    private static string[] PrintedCodes(string text) =>
        [.. LabelCodes().Matches(text).Select(match => LabelCode.Read(match.Groups[1].Value)).Distinct(StringComparer.Ordinal)];

    private static bool IsSame(string label, string name) =>
        string.Equals(Fold(label).Trim(), Fold(name), StringComparison.OrdinalIgnoreCase);

    private static bool HasWhole(string text, string wanted)
    {
        for (var at = text.IndexOf(wanted, StringComparison.OrdinalIgnoreCase); at >= 0 && wanted.Length > 0;
            at = text.IndexOf(wanted, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + wanted.Length;
            if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (end == text.Length || !char.IsLetterOrDigit(text[end])))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Turkish has an i without a dot and a capital with one. For a search all of them are one letter.</summary>
    private static string Fold(string text) => text.Normalize()
        .Replace(SearchPattern.DotlessI, "i", StringComparison.Ordinal).Replace("\u0130", "i", StringComparison.Ordinal);

    [GeneratedRegex(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Words();

    // It looks ahead only, so a word before the code does not take its first group away.
    [GeneratedRegex(
        @"(?<![\p{L}\p{N}])(?=([0-9A-Za-z]{5}[\s-]*[0-9A-Za-z]{5})(?![\p{L}\p{N}]))", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LabelCodes();
}
