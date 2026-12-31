using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// How an outside system names a part of ours at one store. The rows of a store and a supplier are written anew with each
/// catalogue. What the outside system has in stock is information only: nothing here reserves it.
/// </summary>
public sealed class QuickPart : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string SourceSystem { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid WarehouseId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid PartId { get; init; }

    /// <summary>The number under which the outside system takes the order.</summary>
    public required string OutsideCode { get; init; }

    public string? MakerCode { get; init; }

    /// <summary>What tells two similar parts apart, such as the size of a gasket.</summary>
    public string? Variant { get; init; }

    /// <summary>The offer with the price of the catalogue.</summary>
    public required Guid QuoteLineId { get; init; }

    public decimal? StockQuantity { get; set; }

    /// <summary>When the outside system counted, by its own word.</summary>
    public DateTimeOffset? StockAt { get; set; }

    public required DateTimeOffset UpdatedAt { get; init; }
}

public enum SkuReviewReason
{
    /// <summary>We have no active part with this number.</summary>
    UnknownSku,

    /// <summary>Two codes of the catalogue name the same part, so nobody can tell which one is right.</summary>
    DuplicateSku,

    /// <summary>The outside system names another part of ours than the person who mapped the code.</summary>
    OtherSku,

    /// <summary>The price or the pack does not fit the part.</summary>
    WrongPrice,

    /// <summary>A stock figure came for a code that no catalogue named.</summary>
    UnknownCode,

    /// <summary>A stock figure came for a code that two suppliers of the store use for different parts.</summary>
    AmbiguousCode,
}

public enum SkuReviewState
{
    Open,

    /// <summary>A person named the part. Each later catalogue uses it.</summary>
    Mapped,

    /// <summary>A person decided that the code is not needed here. Only a person who names its part brings it back.</summary>
    Dismissed,

    /// <summary>A later catalogue was right by itself.</summary>
    Resolved,
}

/// <summary>A code of an outside system that a person has to look at before anything is ordered with it.</summary>
public sealed class SkuReview : ITenantOwned
{
    public const string Subject = "sku_review";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string SourceSystem { get; init; }

    /// <summary>Two suppliers can use the same code. A report of stock names no supplier, so it is empty there.</summary>
    public Guid? VendorId { get; init; }

    public required string OutsideCode { get; init; }

    public string? Sku { get; set; }

    public string? Name { get; set; }

    public required SkuReviewReason Reason { get; set; }

    public SkuReviewState State { get; set; }

    /// <summary>The part that a person named.</summary>
    public Guid? PartId { get; set; }

    /// <summary>The number that stood in the review when a person named the part. Only a person changes it.</summary>
    public string? ConfirmedSku { get; set; }

    public required DateTimeOffset SeenAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public int Version { get; set; } = 1;
}
