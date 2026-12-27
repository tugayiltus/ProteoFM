using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Parts;

/// <summary>What a quantity counts. <see cref="StockRules.AllowsFractions"/> says which ones can be divided.</summary>
public enum PartUnit
{
    Piece,
    Pair,
    Set,
    Box,
    Roll,
    Meter,
    SquareMeter,
    Liter,
    Kilogram,
}

/// <summary>One technical property, for example "Thread" and "M8".</summary>
public sealed record PartProperty(string Name, string Value);

/// <summary>A spare part or a consumable in the catalogue of the organization. Its stock is held per bin.</summary>
public sealed class Part : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "part";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Sku { get; set; }

    /// <summary>The SKU in capitals. Two parts cannot differ only in the case of their letters.</summary>
    public required string NormalizedSku { get; set; }

    public required string Name { get; set; }

    public string? Category { get; set; }

    /// <summary>What a scanner reads from the package. It is only compared, and never opens anything by itself.</summary>
    public string? Barcode { get; set; }

    /// <summary>Stays as it is once the ledger has a quantity in this unit.</summary>
    public required PartUnit Unit { get; set; }

    public List<PartProperty> Properties { get; set; } = [];

    public string? SupplierCode { get; set; }

    public string? SupplierName { get; set; }

    public int? LeadTimeDays { get; set; }

    /// <summary>What should always be there. Holds for each warehouse.</summary>
    public decimal? MinimumStock { get; set; }

    /// <summary>What an order fills the warehouse up to.</summary>
    public decimal? MaximumStock { get; set; }

    /// <summary>Below this the worker proposes an order. Without it there is no proposal.</summary>
    public decimal? ReorderPoint { get; set; }

    /// <summary>Set together with the currency.</summary>
    public decimal? UnitCost { get; set; }

    /// <summary>Three capital letters, for example "EUR".</summary>
    public string? Currency { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>Another part that can stand in for a part. People read it; nothing is exchanged by itself.</summary>
public sealed class PartEquivalent : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid PartId { get; init; }

    public required Guid EquivalentId { get; init; }

    /// <summary>Why it fits, and what to look out for.</summary>
    public required string Reason { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>An asset that uses the part.</summary>
public sealed class PartAsset : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid PartId { get; init; }

    public required Guid AssetId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
