using System.Globalization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Parts;

namespace ProteoFM.Modules.Purchasing;

public enum PurchaseOrderState
{
    /// <summary>The current version can be changed.</summary>
    Draft,

    /// <summary>Waits for a decision.</summary>
    Submitted,
    Approved,
    Rejected,

    /// <summary>The vendor has it and has not answered.</summary>
    Sent,
    Accepted,
    Declined,
    PartlyReceived,
    Received,

    /// <summary>The rest was cancelled for a reason.</summary>
    Closed,
}

/// <summary>
/// An order for parts. What is ordered stands in its versions, which stay as they were decided (ADR-0067).
/// </summary>
public sealed class PurchaseOrder : ITenantOwned
{
    public const string Subject = "purchase_order";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The store that receives the goods.</summary>
    public required Guid WarehouseId { get; init; }

    public Guid? QueueId { get; init; }

    public required Guid VendorId { get; init; }

    public required int Year { get; init; }

    public required int Sequence { get; init; }

    public PurchaseOrderState State { get; set; }

    /// <summary>The version that the state is about. Earlier ones are history.</summary>
    public int CurrentVersion { get; set; } = 1;

    /// <summary>The version that the vendor sees. Null while it sees nothing.</summary>
    public int? SentVersion { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public string? CloseReason { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    public string Number => string.Create(CultureInfo.InvariantCulture, $"PO-{Year}-{Sequence:D5}");
}

/// <summary>The last number that the organization gave to an order in a year.</summary>
public sealed class PurchaseOrderCounter : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required int Year { get; init; }

    public required int Last { get; set; }
}

public enum PurchaseDecision
{
    Approved,
    Rejected,
}

/// <summary>One version of an order. After it was submitted it stays, also when it was rejected.</summary>
public sealed class PurchaseOrderVersion : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid OrderId { get; init; }

    public required int Number { get; init; }

    public required string Currency { get; set; }

    public required string DeliveryAddress { get; set; }

    public required string InvoiceAddress { get; set; }

    public string? Note { get; set; }

    /// <summary>The sum of the lines without tax. The lines are rounded, the sums are not rounded again.</summary>
    public decimal NetTotal { get; set; }

    public decimal TaxTotal { get; set; }

    public decimal GrossTotal { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public Guid? SubmittedBy { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    public PurchaseDecision? Decision { get; set; }

    public Guid? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public string? DecisionReason { get; set; }
}

/// <summary>A line of one version. It keeps a copy of the part and of the chosen price, whatever happens to them later.</summary>
public sealed class PurchaseOrderLine : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid OrderId { get; init; }

    public required int VersionNumber { get; init; }

    public required int Position { get; init; }

    public required Guid PartId { get; init; }

    public required string Sku { get; init; }

    public required string PartName { get; init; }

    public required PartUnit Unit { get; init; }

    public Guid? RequestId { get; init; }

    /// <summary>The offer line that the price was copied from.</summary>
    public Guid? QuoteLineId { get; init; }

    public string? VendorCode { get; init; }

    /// <summary>In the unit of the part. Always whole packs.</summary>
    public required decimal Quantity { get; init; }

    public required decimal PackSize { get; init; }

    public required decimal PackPrice { get; init; }

    public required decimal DiscountPercent { get; init; }

    public required decimal TaxPercent { get; init; }

    public required decimal Carriage { get; init; }

    public int? DeliveryDays { get; init; }

    public required decimal Net { get; init; }

    public required decimal Tax { get; init; }

    public required decimal Gross { get; init; }
}

public enum PurchaseUpdateKind
{
    Accepted,
    Declined,
    Shipped,
}

public enum PurchaseUpdateSource
{
    /// <summary>A person of the vendor wrote it in the portal.</summary>
    Portal,

    /// <summary>The organization wrote down what the vendor said.</summary>
    Organization,
}

/// <summary>What the vendor answered about a version that was sent.</summary>
public sealed class PurchaseOrderUpdate : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VendorId { get; init; }

    public required Guid OrderId { get; init; }

    public required int VersionNumber { get; init; }

    public required PurchaseUpdateKind Kind { get; init; }

    public required PurchaseUpdateSource Source { get; init; }

    public string? Text { get; init; }

    /// <summary>The day on which the vendor expects the goods to arrive.</summary>
    public DateOnly? ExpectedOn { get; init; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }
}
