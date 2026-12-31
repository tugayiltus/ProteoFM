using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

public enum OutsideStockState
{
    /// <summary>The outside system never said.</summary>
    Unknown,

    Fresh,

    /// <summary>The figure is too old to plan with.</summary>
    Old,
}

/// <param name="Id">Changes with each catalogue.</param>
/// <param name="SourceSystem">Where the row comes from.</param>
/// <param name="OutsideCode">Orders reach the supplier with this number.</param>
/// <param name="MakerCode">The number of the maker, or empty.</param>
/// <param name="Variant">What tells it from a similar part, or empty.</param>
/// <param name="StockQuantity">What the outside system says to have. Only information: nothing is reserved there.</param>
/// <param name="StockAt">When the outside system counted, or empty.</param>
/// <param name="CatalogAt">When the catalogue came.</param>
/// <param name="Assets">The assets of the site that the part fits. Empty for somebody who does not see assets.</param>
public sealed record QuickPartItem(
    Guid Id, string SourceSystem, Guid FacilityId, Guid WarehouseId, string WarehouseName, Guid PartId, string Sku,
    string PartName, PartUnit Unit, string OutsideCode, string? MakerCode, string? Variant, decimal? StockQuantity,
    DateTimeOffset? StockAt, OutsideStockState StockState, DateTimeOffset CatalogAt, IReadOnlyList<PartAssetItem> Assets);

/// <param name="Search">Part of a number or of the name.</param>
/// <param name="AssetId">Only parts that fit this asset.</param>
public sealed record QuickPartFilter(Guid? WarehouseId, Guid? AssetId, string? Search);

/// <summary>The short catalogue of each store, for everybody who sees the stock there. It names no prices.</summary>
public sealed class QuickPartService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, IOptions<IntegrationOptions> options,
    TimeProvider clock)
{
    private sealed record Row(QuickPart Quick, Part Part, string WarehouseName);

    public Task<Page<QuickPartItem>> ListAsync(
        ActiveSession active, QuickPartFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
            {
                var scope = AccessRules.ScopeOf(grants, Permission.ViewStock)
                    ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
                var fitting = AccessRules.ScopeOf(grants, Permission.ViewAssetNames) is { } names ? assets.Within(names) : null;
                if (filter.AssetId is { } assetId && (fitting is null || !await fitting.AnyAsync(row => row.Id == assetId, token)))
                {
                    return new Page<QuickPartItem>([], 0);
                }

                var rows = Narrow(scope, filter);
                var found = await rows.OrderBy(row => row.Part.Name).ThenBy(row => row.Quick.OutsideCode)
                    .ThenBy(row => row.Quick.Id).Skip(page.Offset).Take(page.Size)
                    .Select(row => new Row(row.Quick, row.Part, row.WarehouseName)).ToListAsync(token);
                return new Page<QuickPartItem>(await DescribeAsync(found, fitting, token), await rows.CountAsync(token));
            },
            cancellationToken);
    }

    private sealed class Joined
    {
        public required QuickPart Quick { get; init; }

        public required Part Part { get; init; }

        public required string WarehouseName { get; init; }
    }

    private IQueryable<Joined> Narrow(AccessScope scope, QuickPartFilter filter)
    {
        var rows = context.QuickParts.AsNoTracking().Where(row =>
            (filter.WarehouseId == null || row.WarehouseId == filter.WarehouseId)
            && (filter.AssetId == null
                || context.PartAssets.Any(link => link.PartId == row.PartId && link.AssetId == filter.AssetId)));
        if (scope.FacilityIds is { } sites)
        {
            rows = rows.Where(row => sites.Contains(row.FacilityId));
        }

        var joined = rows
            .Join(context.Parts, row => row.PartId, part => part.Id, (row, part) => new { row, part })
            .Join(context.Warehouses, pair => pair.row.WarehouseId, store => store.Id, (pair, store) =>
                new Joined { Quick = pair.row, Part = pair.part, WarehouseName = store.Name });
        if (string.IsNullOrWhiteSpace(filter.Search))
        {
            return joined;
        }

        var pattern = SearchPattern.Containing(filter.Search);
        return joined.Where(row =>
            EF.Functions.ILike(row.Quick.OutsideCode, pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Quick.MakerCode!, pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Part.Sku, pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Part.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
    }

    private async Task<List<QuickPartItem>> DescribeAsync(
        List<Row> rows, IQueryable<Asset>? visible, CancellationToken cancellationToken)
    {
        var parts = rows.Select(row => row.Part.Id).ToList();
        var links = visible is null
            ? []
            : await context.PartAssets.Where(link => parts.Contains(link.PartId))
                .Join(visible, link => link.AssetId, asset => asset.Id, (link, asset) => new { link.PartId, Asset = asset })
                .OrderBy(pair => pair.Asset.Code)
                .Select(pair => new { pair.PartId, pair.Asset.FacilityId, pair.Asset.Id, pair.Asset.Code, pair.Asset.Name })
                .ToListAsync(cancellationToken);
        var fresh = clock.GetUtcNow() - TimeSpan.FromHours(options.Value.StockIsOldAfterHours);
        return [.. rows.Select(row => new QuickPartItem(
            row.Quick.Id, row.Quick.SourceSystem, row.Quick.FacilityId, row.Quick.WarehouseId, row.WarehouseName, row.Part.Id,
            row.Part.Sku, row.Part.Name, row.Part.Unit, row.Quick.OutsideCode, row.Quick.MakerCode, row.Quick.Variant,
            row.Quick.StockQuantity, row.Quick.StockAt,
            row.Quick.StockAt is not { } at ? OutsideStockState.Unknown
                : at < fresh ? OutsideStockState.Old : OutsideStockState.Fresh,
            row.Quick.UpdatedAt,
            [.. links.Where(link => link.PartId == row.Part.Id && link.FacilityId == row.Quick.FacilityId)
                .Select(link => new PartAssetItem(link.Id, link.Code, link.Name))]))];
    }
}
