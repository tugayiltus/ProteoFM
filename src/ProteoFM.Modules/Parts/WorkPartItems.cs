using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Parts;

/// <summary>A part at work. What the work needs, what is held for it and what it used are three different facts.</summary>
/// <param name="Used">What was issued, less what came back.</param>
/// <param name="Available">
/// On hand less reserved in the facility of the work. Null when the person may not see its stock.
/// </param>
/// <param name="UnitCost">Null as well when the person may not see costs.</param>
/// <param name="Version">Zero as long as nobody wrote down a need.</param>
public sealed record WorkPartItem(
    Guid PartId, string Sku, string Name, PartUnit Unit, decimal Needed, decimal Reserved, decimal Used,
    decimal? Available, decimal? UnitCost, string? Currency, int Version);

/// <param name="WorkOrderId">Null for work that the person does not see. Whoever hands parts out sees the rest.</param>
/// <param name="Remaining">What is still held.</param>
/// <param name="ClosedAt">When nothing was left of it, or somebody released it.</param>
/// <param name="CreatedBy">Null for somebody whose personal data was cleared.</param>
public sealed record ReservationItem(
    Guid Id, Guid? WorkOrderId, string? WorkOrderNumber, Guid PartId, string Sku, string PartName, PartUnit Unit, Guid BinId,
    string BinCode, Guid WarehouseId, string WarehouseName, Guid FacilityId, decimal Quantity, decimal Remaining,
    string? CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset? ClosedAt);

/// <param name="Reservations">The open ones. Empty when the person may not see the stock.</param>
/// <param name="CanPlan">True when the person may write needs, reserve and release.</param>
public sealed record WorkParts(
    IReadOnlyList<WorkPartItem> Parts, IReadOnlyList<ReservationItem> Reservations, bool CanPlan);

/// <param name="Quantity">Zero when the work does not need the part after all.</param>
/// <param name="Version">Zero for a part that the work did not need before.</param>
public sealed record PartNeedChange(
    [property: JsonRequired] decimal Quantity, [property: JsonRequired] int Version);

public sealed record NewReservation(
    [property: JsonRequired] Guid WorkOrderId, [property: JsonRequired] Guid PartId, [property: JsonRequired] Guid BinId,
    [property: JsonRequired] decimal Quantity);

/// <param name="Code">What the person scanned. The code of another part is refused.</param>
/// <param name="Serials">The number of each piece. Needed when the work asks for them.</param>
public sealed record StockIssue(
    [property: JsonRequired] Guid ReservationId, [property: JsonRequired] decimal Quantity, string? Reason = null,
    string? Code = null, IReadOnlyList<string>? Serials = null);

/// <param name="IssueId">The line of the ledger that took the parts out.</param>
/// <param name="BinId">Where they lie now. It can be another bin of the same facility.</param>
/// <param name="Code">What the person scanned. The code of another part is refused.</param>
/// <param name="Serials">The number of each piece. Needed when the issue named them.</param>
public sealed record StockReturn(
    [property: JsonRequired] Guid IssueId, [property: JsonRequired] Guid BinId, [property: JsonRequired] decimal Quantity,
    string? Reason = null, string? Code = null, IReadOnlyList<string>? Serials = null);

/// <summary>One numbered piece and the work that took it.</summary>
/// <param name="WorkOrderId">Null as well when the person may not see the work.</param>
/// <param name="ReturnedAt">Null while the work has it.</param>
public sealed record SerialUseItem(
    Guid Id, Guid PartId, string Sku, string PartName, string Serial, Guid? WorkOrderId, string? WorkOrderNumber,
    Guid IssueId, DateTimeOffset IssuedAt, DateTimeOffset? ReturnedAt);

/// <param name="IsOut">True for pieces that work still has.</param>
public sealed record SerialFilter(
    Guid? PartId = null, Guid? WorkOrderId = null, string? Serial = null, bool? IsOut = null);

public sealed record ReservationFilter(
    Guid? WorkOrderId = null, Guid? PartId = null, Guid? WarehouseId = null, bool? IsOpen = null);
