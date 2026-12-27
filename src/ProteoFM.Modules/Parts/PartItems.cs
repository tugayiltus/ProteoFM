using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Parts;

/// <summary>A part in a list or on a card.</summary>
/// <param name="AllowsFractions">True when a quantity in this unit can have decimal places.</param>
/// <param name="UnitCost">Null as well when the person may not see costs.</param>
/// <param name="OnHand">What lies in the stores of the facilities that the person sees, with what is reserved.</param>
/// <param name="PhotoId">The first photo that passed the scanner.</param>
public sealed record PartItem(
    Guid Id, string Sku, string Name, string? Category, string? Barcode, PartUnit Unit, bool AllowsFractions,
    IReadOnlyList<PartProperty> Properties, string? SupplierCode, string? SupplierName, int? LeadTimeDays,
    decimal? MinimumStock, decimal? MaximumStock, decimal? ReorderPoint, decimal? UnitCost, string? Currency, bool IsActive,
    decimal OnHand, decimal Reserved, Guid? PhotoId, int Version);

/// <param name="Reason">Why it can stand in, and what to look out for.</param>
/// <param name="Available">On hand less reserved, in the facilities that the person sees.</param>
public sealed record EquivalentPart(Guid Id, string Sku, string Name, string Reason, decimal Available);

public sealed record PartAssetItem(Guid Id, string Code, string Name);

/// <param name="Assets">Only the assets of the facilities that the person sees.</param>
public sealed record PartDetails(
    PartItem Part, IReadOnlyList<EquivalentPart> Equivalents, IReadOnlyList<PartAssetItem> Assets);

/// <summary>What people write about a part.</summary>
public record PartContent
{
    [JsonRequired]
    public required string Sku { get; init; }

    [JsonRequired]
    public required string Name { get; init; }

    [JsonRequired]
    public required PartUnit Unit { get; init; }

    public string? Category { get; init; }

    public string? Barcode { get; init; }

    public IReadOnlyList<PartProperty> Properties { get; init; } = [];

    public string? SupplierCode { get; init; }

    public string? SupplierName { get; init; }

    public int? LeadTimeDays { get; init; }

    public decimal? MinimumStock { get; init; }

    public decimal? MaximumStock { get; init; }

    public decimal? ReorderPoint { get; init; }

    public decimal? UnitCost { get; init; }

    public string? Currency { get; init; }
}

public sealed record PartChange : PartContent
{
    [JsonRequired]
    public required bool IsActive { get; init; }

    [JsonRequired]
    public required int Version { get; init; }
}

public sealed record NewEquivalent(
    [property: JsonRequired] Guid EquivalentId, [property: JsonRequired] string Reason);

public sealed record NewPartAsset([property: JsonRequired] Guid AssetId);

/// <param name="Search">Looks in the SKU, the name, the barcode, the category, the supplier, and the stores and bins.</param>
/// <param name="AssetId">Only the parts that this asset uses.</param>
public sealed record PartFilter(
    string? Search = null, string? Category = null, string? Supplier = null, Guid? WarehouseId = null, Guid? BinId = null,
    Guid? AssetId = null, bool? IsActive = null);

public enum PartGrouping
{
    Category,
    Supplier,
    Warehouse,
    Bin,
}

/// <param name="Id">The warehouse or the bin. Null for a category or a supplier.</param>
/// <param name="Name">Null for the parts without a category or a supplier.</param>
public sealed record PartGroup(Guid? Id, string? Name, int Parts);
