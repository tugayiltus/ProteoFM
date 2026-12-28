using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Parts;

/// <summary>What there is of a part in one bin. Changes only in the transaction that writes the ledger.</summary>
public sealed class StockBalance : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PartId { get; init; }

    public required Guid BinId { get; init; }

    public required Guid WarehouseId { get; init; }

    public required Guid FacilityId { get; init; }

    public decimal OnHand { get; set; }

    /// <summary>What the open reservations hold. It is still in the bin.</summary>
    public decimal Reserved { get; set; }

    /// <summary>Since when the worker should compare the warehouse with the reorder point. Empty when it has done so.</summary>
    public DateTimeOffset? CheckDueAt { get; set; }
}

public enum StockMovementKind
{
    Receipt,

    /// <summary>Taken out for work. It uses up a reservation.</summary>
    Issue,

    /// <summary>Brought back from work. It names the issue.</summary>
    Return,
    TransferOut,
    TransferIn,

    /// <summary>The difference between the count and the balance.</summary>
    Count,

    /// <summary>Received goods went back to the vendor.</summary>
    SupplierReturn,

    /// <summary>The receipt of a delivery was a mistake and is taken back.</summary>
    Reversal,
}

/// <summary>One line of the ledger. Nobody can change or delete it; a correction is a new line.</summary>
public sealed class StockMovement : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "stock_movement";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PartId { get; init; }

    public required Guid BinId { get; init; }

    public required Guid WarehouseId { get; init; }

    public required Guid FacilityId { get; init; }

    public required StockMovementKind Kind { get; init; }

    /// <summary>What the bin gained. Negative when something left it.</summary>
    public required decimal Quantity { get; init; }

    /// <summary>What was in the bin afterwards.</summary>
    public required decimal OnHandAfter { get; init; }

    /// <summary>Required for a count, optional for everything else.</summary>
    public string? Reason { get; init; }

    /// <summary>The same for both lines of a transfer.</summary>
    public Guid? TransferId { get; init; }

    /// <summary>The issue that a return brings back.</summary>
    public Guid? ReturnsId { get; init; }

    /// <summary>The work that used the part. Set for an issue and its returns.</summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>The cost of a unit at this moment, as the catalogue had it.</summary>
    public decimal? UnitCost { get; init; }

    public string? Currency { get; init; }

    public required Guid MovedBy { get; init; }

    public required DateTimeOffset MovedAt { get; init; }
}
