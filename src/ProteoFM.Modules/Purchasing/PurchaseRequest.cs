using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Purchasing;

public enum PurchaseRequestState
{
    /// <summary>Waits for somebody who orders it.</summary>
    Open,

    /// <summary>A line of an order has it.</summary>
    Ordered,
    Cancelled,
}

/// <summary>
/// Asks for a quantity of a part: for work that lacks it, for a store that runs low, or for the site. It buys nothing by
/// itself.
/// </summary>
public sealed class PurchaseRequest : ITenantOwned
{
    public const string Subject = "purchase_request";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>Null when no queue of the site takes the category.</summary>
    public Guid? QueueId { get; init; }

    public required Guid PartId { get; init; }

    /// <summary>In the unit of the part.</summary>
    public required decimal Quantity { get; init; }

    /// <summary>The store that needs it. Null when the order may choose one.</summary>
    public Guid? WarehouseId { get; init; }

    /// <summary>The work that lacks the part.</summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>The proposal of the stock that somebody accepted.</summary>
    public Guid? StockProposalId { get; init; }

    /// <summary>The vendor that is proposed. The order decides.</summary>
    public Guid? VendorId { get; init; }

    public DateOnly? NeededOn { get; init; }

    public string? Note { get; init; }

    public PurchaseRequestState State { get; set; }

    /// <summary>The order that has it, as long as the state is Ordered.</summary>
    public Guid? OrderId { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public string? CancelReason { get; set; }

    public int Version { get; set; } = 1;
}
