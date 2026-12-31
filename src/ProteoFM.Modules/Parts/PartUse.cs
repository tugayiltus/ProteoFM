using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Parts;

/// <summary>What work needs of a part. It takes nothing from any bin; what was reserved and used stands elsewhere.</summary>
public sealed class PartNeed : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid PartId { get; init; }

    /// <summary>Zero when the work does not need it any more.</summary>
    public required decimal Quantity { get; set; }

    /// <summary>What the person takes along as well. It came from the template.</summary>
    public decimal SpareQuantity { get; init; }

    /// <summary>Whether each piece is named by its serial number when it is handed out.</summary>
    public bool NeedsSerial { get; init; }

    public required Guid ChangedBy { get; set; }

    public required DateTimeOffset ChangedAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>Keeps a quantity in one bin for one work order.</summary>
public sealed class StockReservation : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "stock_reservation";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid PartId { get; init; }

    public required Guid BinId { get; init; }

    public required Guid WarehouseId { get; init; }

    /// <summary>The facility of the warehouse and of the work.</summary>
    public required Guid FacilityId { get; init; }

    public required decimal Quantity { get; init; }

    /// <summary>What it still holds. An issue makes it smaller, a release ends it.</summary>
    public required decimal Remaining { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When nothing was left of it, by an issue or by a release.</summary>
    public DateTimeOffset? ClosedAt { get; set; }
}
