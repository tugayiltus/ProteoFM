using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Parts;

/// <summary>What there is of a part in one bin.</summary>
/// <param name="Reserved">The share of <paramref name="OnHand"/> that is promised to work.</param>
/// <param name="UnitCost">Null as well when the person may not see the costs of this facility.</param>
public sealed record StockItem(
    Guid PartId, string Sku, string PartName, PartUnit Unit, Guid BinId, string BinCode, Guid WarehouseId,
    string WarehouseName, Guid FacilityId, decimal OnHand, decimal Reserved, decimal? UnitCost, string? Currency);

/// <summary>One line of the ledger.</summary>
/// <param name="Quantity">What the bin gained. Negative when something left it.</param>
/// <param name="Returned">What came back of an issue. Zero for every other line.</param>
/// <param name="WorkOrderId">Null as well for work that the person does not see.</param>
/// <param name="MovedBy">Null for somebody whose personal data was cleared.</param>
public sealed record StockMovementItem(
    Guid Id, StockMovementKind Kind, Guid PartId, string Sku, string PartName, PartUnit Unit, Guid BinId, string BinCode,
    Guid WarehouseId, string WarehouseName, Guid FacilityId, decimal Quantity, decimal OnHandAfter, decimal Returned,
    string? Reason, Guid? TransferId, Guid? ReturnsId, Guid? WorkOrderId, string? WorkOrderNumber, decimal? UnitCost,
    string? Currency, string? MovedBy, DateTimeOffset MovedAt);

/// <summary>What a write did.</summary>
/// <param name="Stock">The bin afterwards. For a transfer the one that took the parts.</param>
/// <param name="Movement">Null for a count without a difference.</param>
public sealed record StockChange(StockItem Stock, StockMovementItem? Movement);

public sealed record StockReceipt(
    [property: JsonRequired] Guid PartId, [property: JsonRequired] Guid BinId, [property: JsonRequired] decimal Quantity,
    string? Reason = null);

public sealed record StockTransfer(
    [property: JsonRequired] Guid PartId, [property: JsonRequired] Guid FromBinId, [property: JsonRequired] Guid ToBinId,
    [property: JsonRequired] decimal Quantity, string? Reason = null);

/// <param name="Counted">What really lies in the bin.</param>
/// <param name="Reason">Required when that is not what the ledger says.</param>
public sealed record StockCount(
    [property: JsonRequired] Guid PartId, [property: JsonRequired] Guid BinId, [property: JsonRequired] decimal Counted,
    string? Reason = null);

/// <summary>A part that lies in a store and that nobody took out for work in the chosen time.</summary>
/// <param name="LastIssuedAt">Null when it never was, or when only work took it that the person may not know of.</param>
/// <param name="UnitCost">Null as well when the person may not see the costs of this facility.</param>
public sealed record SlowPartItem(
    Guid PartId, string Sku, string PartName, PartUnit Unit, Guid WarehouseId, string WarehouseName, Guid FacilityId,
    decimal OnHand, DateTimeOffset? LastIssuedAt, decimal? UnitCost, string? Currency);

public sealed record StockFilter(
    Guid? PartId = null, Guid? FacilityId = null, Guid? WarehouseId = null, Guid? BinId = null);

/// <param name="From">The first moment.</param>
/// <param name="Until">The moment after the last one.</param>
public sealed record MovementFilter(
    Guid? PartId = null, Guid? FacilityId = null, Guid? WarehouseId = null, Guid? BinId = null, Guid? WorkOrderId = null,
    StockMovementKind? Kind = null, DateTimeOffset? From = null, DateTimeOffset? Until = null);
