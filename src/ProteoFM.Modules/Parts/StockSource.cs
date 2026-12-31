using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Parts;

/// <summary>
/// Says that another system keeps the quantities of a store or of a part. Without such a row ProteoFM keeps them. While there
/// is one, the quantities change only by a list of that system (ADR-0075).
/// </summary>
public sealed class StockSource : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "stock_source";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The site of the store. Null for a part, which belongs to no site.</summary>
    public Guid? FacilityId { get; init; }

    /// <summary>The store. Either this or the part is set.</summary>
    public Guid? WarehouseId { get; init; }

    /// <summary>The part, in all stores. It goes before the source of a store.</summary>
    public Guid? PartId { get; init; }

    /// <summary>What the organization calls the other system.</summary>
    public required string Name { get; init; }

    /// <summary>Null until the first list came.</summary>
    public DateTimeOffset? LastReconciledAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <param name="WarehouseId">The store. Either this or the part.</param>
/// <param name="PartId">The part in all stores. It needs the right for the whole organization.</param>
/// <param name="Name">What the organization calls the other system.</param>
public sealed record NewStockSource(Guid? WarehouseId, Guid? PartId, [property: JsonRequired] string Name);

/// <param name="FacilityId">The site of the store. Null for a part.</param>
/// <param name="LastReconciledAt">When the last list of the other system was taken over. Null before the first one.</param>
public sealed record StockSourceItem(
    Guid Id, NamedReference? Warehouse, NamedReference? Part, Guid? FacilityId, string Name,
    DateTimeOffset? LastReconciledAt, int Version);

/// <param name="Quantity">What the other system says that the bin has.</param>
public sealed record ReconciledBin(
    [property: JsonRequired] Guid PartId, [property: JsonRequired] Guid BinId, [property: JsonRequired] decimal Quantity);

/// <summary>A list of the other system. What it does not name stays as it is.</summary>
/// <param name="Source">The system that the list comes from. Any other than the named one is refused.</param>
/// <param name="Bins">At most 1,000, and each part once for each bin.</param>
/// <param name="Version">The version of the source that the person saw.</param>
public sealed record StockReconciliation(
    [property: JsonRequired] string Source, [property: JsonRequired] IReadOnlyList<ReconciledBin> Bins,
    [property: JsonRequired] int Version);

/// <param name="Changed">The bins whose quantity was another one before.</param>
public sealed record StockReconciliationResult(StockSourceItem Source, int Changed);
