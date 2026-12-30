using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>Who keeps the quantities of a part in a store.</summary>
internal static class StockSources
{
    /// <summary>
    /// The sources that say something about this part, for each of the stores that has one. The source of the part goes before
    /// the one of a store, so there is always at most one.
    /// </summary>
    public static async Task<Dictionary<Guid, StockSource>> SourcesOfAsync(
        this ProteoDbContext context, Guid partId, IReadOnlyCollection<Guid> warehouseIds, CancellationToken cancellationToken)
    {
        var stores = warehouseIds.Distinct().ToArray();
        var rows = await context.StockSources.AsNoTracking()
            .Where(row => row.PartId == partId || (row.WarehouseId != null && stores.Contains(row.WarehouseId.Value)))
            .ToListAsync(cancellationToken);
        return rows.Find(row => row.PartId == partId) is { } ofPart
            ? stores.ToDictionary(store => store, _ => ofPart)
            : rows.ToDictionary(row => row.WarehouseId!.Value);
    }

    public static RejectedException KeptElsewhere() => new(RejectionKind.Conflict, "stock.source_is_elsewhere");
}
