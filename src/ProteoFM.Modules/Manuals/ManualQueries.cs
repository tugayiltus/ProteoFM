using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Manuals;

/// <summary>The manuals that fit an asset.</summary>
/// <param name="Reason">The error code that says why no step can come from a manual. Empty when one can be used.</param>
/// <param name="InForce">Those of exactly its manufacturer and model that are in force, the latest first.</param>
/// <param name="Usable">Those of them that have a clean file.</param>
internal sealed record ManualMatch(string? Reason, IReadOnlyList<Manual> InForce, IReadOnlyList<Manual> Usable);

internal static class ManualRefusals
{
    /// <summary>Without both the manufacturer and the model nobody can say which manual is right.</summary>
    public const string AssetWithoutModel = "manual.asset_without_model";

    public const string NoneFits = "manual.none_fits";

    public const string NotInForce = "manual.not_in_force";

    public const string FileNotReady = "manual.file_not_ready";

    public static RejectedException Conflict(string code) => new(RejectionKind.Conflict, code);

    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");
}

internal static class ManualQueries
{
    /// <summary>
    /// Compares the whole names, letter by letter. A name that is only similar can be another machine, so it never fits.
    /// </summary>
    public static async Task<ManualMatch> MatchManualsAsync(
        this ProteoDbContext context, Asset asset, DateOnly today, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(asset.Brand) || string.IsNullOrWhiteSpace(asset.Model))
        {
            return new ManualMatch(ManualRefusals.AssetWithoutModel, [], []);
        }

        var fitting = await context.Manuals.AsNoTracking()
            .Where(row => row.Manufacturer == asset.Brand && row.Model == asset.Model)
            .OrderByDescending(row => row.StartsOn).ThenByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
            .ToListAsync(cancellationToken);
        var inForce = fitting.Where(row => row.IsInForce(today)).ToList();
        if (inForce.Count == 0)
        {
            return new ManualMatch(fitting.Count == 0 ? ManualRefusals.NoneFits : ManualRefusals.NotInForce, [], []);
        }

        var fileIds = inForce.Select(row => row.FileId).ToList();
        var clean = await context.Files
            .Where(file => fileIds.Contains(file.Id) && file.ScanState == FileScanState.Clean)
            .Select(file => file.Id).ToListAsync(cancellationToken);
        var usable = inForce.Where(row => row.FileId is { } fileId && clean.Contains(fileId)).ToList();
        return new ManualMatch(usable.Count == 0 ? ManualRefusals.FileNotReady : null, inForce, usable);
    }

    /// <summary>Holds the manual until the end of the transaction. Nobody can end or withdraw it meanwhile.</summary>
    public static Task<Manual?> KeepManualAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Manuals.FromSql($"SELECT * FROM org.manuals WHERE id = {id} FOR SHARE").AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
}
