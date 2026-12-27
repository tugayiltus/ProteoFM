using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Purchasing;

/// <summary>One import of the catalogue of a vendor. The next one takes back the offers of the one before.</summary>
public sealed class CatalogVersion : ITenantOwned
{
    public const string Subject = "supplier_catalog";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required int Number { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>What a vendor offers in one currency for a time. Its lines never change: a new price is a new offer.</summary>
public sealed class SupplierOffer : ITenantOwned
{
    public const string Subject = "supplier_offer";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    /// <summary>Null for an offer that somebody typed in.</summary>
    public Guid? CatalogVersionId { get; init; }

    /// <summary>What the vendor calls the offer.</summary>
    public string? Reference { get; init; }

    public required string Currency { get; init; }

    public required DateOnly ValidFrom { get; init; }

    /// <summary>The last day that counts.</summary>
    public required DateOnly ValidUntil { get; init; }

    public DateTimeOffset? WithdrawnAt { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>Leads the product code of a vendor to an own part, with its price.</summary>
public sealed class QuoteLine : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid OfferId { get; init; }

    public required Guid PartId { get; init; }

    public required string VendorCode { get; init; }

    /// <summary>How much of the unit of the part one pack holds.</summary>
    public required decimal PackSize { get; init; }

    /// <summary>The price of one pack before the discount and without tax.</summary>
    public required decimal PackPrice { get; init; }

    public decimal DiscountPercent { get; init; }

    public decimal TaxPercent { get; init; }

    /// <summary>What the delivery of the line costs without tax, however many packs it has.</summary>
    public decimal Carriage { get; init; }

    public int? DeliveryDays { get; init; }
}
