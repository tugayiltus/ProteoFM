using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Purchasing;

public enum PurchaseReceiptKind
{
    Receipt,

    /// <summary>Goods went back to the vendor.</summary>
    Return,

    /// <summary>The receipt was a mistake and is taken back.</summary>
    Reversal,
}

/// <summary>Goods that came in for an approved version, or that left again. It is never changed.</summary>
public sealed class PurchaseReceipt : ITenantOwned
{
    public const string Subject = "purchase_receipt";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid OrderId { get; init; }

    public required int VersionNumber { get; init; }

    public required PurchaseReceiptKind Kind { get; init; }

    /// <summary>The receipt that a return or a reversal is about.</summary>
    public Guid? SourceId { get; init; }

    public string? DeliveryNote { get; init; }

    public string? Reason { get; init; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }
}

/// <summary>The quantity of one line in one bin, together with its line of the stock ledger.</summary>
public sealed class PurchaseReceiptLine : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid ReceiptId { get; init; }

    public required Guid OrderId { get; init; }

    public required int VersionNumber { get; init; }

    public required Guid OrderLineId { get; init; }

    public required Guid PartId { get; init; }

    public required Guid MovementId { get; init; }

    /// <summary>Negative when the goods left again, like in the ledger.</summary>
    public required decimal Quantity { get; init; }

    /// <summary>The line of the receipt that a return or a reversal takes back.</summary>
    public Guid? SourceLineId { get; init; }
}
