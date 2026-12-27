using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Purchasing;

/// <param name="Quantity">In the unit of the part. A pack that arrived incomplete can be written down as it is.</param>
public sealed record NewPurchaseReceiptLine(
    [property: JsonRequired] Guid OrderLineId, [property: JsonRequired] Guid BinId,
    [property: JsonRequired] decimal Quantity);

/// <param name="OrderVersion">The version of the order that the goods were checked against.</param>
/// <param name="Version">The version of the record that the person has seen.</param>
public sealed record NewPurchaseReceipt(
    [property: JsonRequired] int OrderVersion, [property: JsonRequired] int Version,
    [property: JsonRequired] IReadOnlyList<NewPurchaseReceiptLine> Lines, string? DeliveryNote = null);

public sealed record NewPurchaseReturnLine(
    [property: JsonRequired] Guid ReceiptLineId, [property: JsonRequired] decimal Quantity);

public sealed record NewPurchaseReturn(
    [property: JsonRequired] int Version, [property: JsonRequired] string Reason,
    [property: JsonRequired] IReadOnlyList<NewPurchaseReturnLine> Lines);

/// <summary>
/// Books goods in and out through the ledger, in the transaction that changes the order. The order is held alone, so two
/// people do not receive the same goods, and a repeated request finds another version of the record (ADR-0067).
/// </summary>
public sealed class PurchaseReceiptService(
    ProteoDbContext context, PurchaseGate gate, PurchaseOrderReader reader, StockLedger ledger, EventRecorder events,
    TimeProvider clock)
{
    private const int MostLines = 400;

    public Task<PurchaseOrderDetails> ReceiveAsync(
        ActiveSession active, Guid orderId, NewPurchaseReceipt receipt, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(receipt);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("deliveryNote", receipt.DeliveryNote, Lengths.Name);
        CheckLines(errors, receipt.Lines, line => line.Quantity);
        RejectedException.ThrowIfAny(errors);
        return gate.WriteAsync<PurchaseOrderDetails>(active, key, async (view, token) =>
        {
            var order = await HoldAsync(view, orderId, receipt.Version, token);

            // An old version is refused by its name, whatever state the order has now.
            if (order.CurrentVersion != receipt.OrderVersion || order.SentVersion != receipt.OrderVersion)
            {
                throw PurchaseRefusals.OutdatedVersion();
            }

            if (!PurchaseRules.Allows(order.State, PurchaseOrderAction.Receive))
            {
                throw PurchaseRefusals.WrongStatus();
            }

            var ordered = await context.PurchaseOrderLines.AsNoTracking()
                .Where(line => line.OrderId == orderId && line.VersionNumber == order.CurrentVersion)
                .ToDictionaryAsync(line => line.Id, token);
            await RequireNotMoreAsync(ordered, receipt.Lines, token);
            var row = Add(order, PurchaseReceiptKind.Receipt, active.UserId, receipt.DeliveryNote);
            var bookings = receipt.Lines.Select((line, index) => new Booking(
                ordered[line.OrderLineId], line.BinId, line.Quantity, SourceLineId: null, index)).ToList();
            await BookAsync(order, row, bookings, StockMovementKind.Receipt, token);
            return await SettleAsync(
                order, row, bookings, ordered, "purchase_order.received", active.UserId, view, location, token);
        }, cancellationToken);
    }

    /// <summary>Sends goods back to the vendor. They leave the bin that received them, and the order expects them again.</summary>
    public Task<PurchaseOrderDetails> ReturnAsync(
        ActiveSession active, Guid receiptId, NewPurchaseReturn request, WriteKey? key, string orders,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        CheckLines(errors, request.Lines, line => line.Quantity);
        if (request.Lines is { } wanted && wanted.Select(line => line.ReceiptLineId).Distinct().Count() != wanted.Count)
        {
            errors["lines"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return TakeBackAsync(
            active, receiptId, request.Version, PurchaseReceiptKind.Return, request.Reason.Trim(),
            rest => request.Lines!.Select((line, index) => (line, index)).ToDictionary(
                item => rest.ContainsKey(item.line.ReceiptLineId)
                    ? item.line.ReceiptLineId
                    : throw FieldChecks.NotSupported($"lines[{item.index}].receiptLineId"),
                item => item.line.Quantity),
            key, orders, cancellationToken);
    }

    /// <summary>Takes a whole receipt back that was a mistake. Both stay in the history.</summary>
    public Task<PurchaseOrderDetails> ReverseAsync(
        ActiveSession active, Guid receiptId, PurchaseOrderReason request, WriteKey? key, string orders,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return TakeBackAsync(
            active, receiptId, request.Version, PurchaseReceiptKind.Reversal, request.Reason.Trim(),
            rest => rest.Values.All(line => line.Rest == line.Quantity)
                ? rest.ToDictionary(line => line.Key, line => line.Value.Quantity)
                : throw PurchaseRefusals.MoreThanReceived(),
            key, orders, cancellationToken);
    }

    private sealed record Booking(PurchaseOrderLine Line, Guid BinId, decimal Quantity, Guid? SourceLineId, int Index);

    private sealed record Arrived(decimal Quantity, decimal Rest, Guid OrderLineId, Guid BinId);

    private Task<PurchaseOrderDetails> TakeBackAsync(
        ActiveSession active, Guid receiptId, int version, PurchaseReceiptKind kind, string reason,
        Func<Dictionary<Guid, Arrived>, Dictionary<Guid, decimal>> choose, WriteKey? key, string orders,
        CancellationToken cancellationToken) =>
        gate.WriteAsync<PurchaseOrderDetails>(active, key, async (view, token) =>
        {
            var source = await context.PurchaseReceipts.AsNoTracking().SingleOrDefaultAsync(
                row => row.Id == receiptId && row.Kind == PurchaseReceiptKind.Receipt, token)
                ?? throw PurchaseRefusals.NotFound();
            var order = await HoldAsync(view, source.OrderId, version, token);
            var arrived = await (
                from line in context.PurchaseReceiptLines
                join movement in context.StockMovements on line.MovementId equals movement.Id
                where line.ReceiptId == receiptId
                select new
                {
                    line.Id,
                    line.Quantity,
                    line.OrderLineId,
                    movement.BinId,
                    Gone = context.PurchaseReceiptLines.Where(other => other.SourceLineId == line.Id)
                        .Sum(other => other.Quantity),
                }).ToDictionaryAsync(
                    line => line.Id, line => new Arrived(line.Quantity, line.Quantity + line.Gone, line.OrderLineId, line.BinId),
                    token);
            var ordered = await context.PurchaseOrderLines.AsNoTracking()
                .Where(line => line.OrderId == order.Id && line.VersionNumber == source.VersionNumber)
                .ToDictionaryAsync(line => line.Id, token);
            var wanted = choose(arrived);
            if (wanted.Any(line => line.Value > arrived[line.Key].Rest))
            {
                throw PurchaseRefusals.MoreThanReceived();
            }

            var row = Add(order, kind, active.UserId, deliveryNote: null, source, reason);
            var bookings = wanted.Select((line, index) => new Booking(
                ordered[arrived[line.Key].OrderLineId], arrived[line.Key].BinId, -line.Value, line.Key, index)).ToList();
            await BookAsync(
                order, row, bookings,
                kind == PurchaseReceiptKind.Return ? StockMovementKind.SupplierReturn : StockMovementKind.Reversal, token);
            return await SettleAsync(
                order, row, bookings, ordered,
                kind == PurchaseReceiptKind.Return ? "purchase_order.returned" : "purchase_order.receipt_reversed",
                active.UserId, view, $"{orders}/{order.Id}", token);
        }, cancellationToken);

    private async Task<PurchaseOrder> HoldAsync(
        PurchaseView view, Guid orderId, int version, CancellationToken cancellationToken)
    {
        var order = await context.HoldOrderAsync(view, orderId, cancellationToken);
        if (!view.Has(Permission.ReceiveStock, order.FacilityId))
        {
            throw PurchaseRefusals.Forbidden();
        }

        PurchaseRefusals.RequireVersion(order.Version, version);
        return order;
    }

    private async Task RequireNotMoreAsync(
        Dictionary<Guid, PurchaseOrderLine> ordered, IReadOnlyList<NewPurchaseReceiptLine> lines,
        CancellationToken cancellationToken)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (!ordered.ContainsKey(lines[index].OrderLineId))
            {
                throw FieldChecks.NotSupported($"lines[{index}].orderLineId");
            }
        }

        var before = await context.ReceivedAsync(ordered.Keys, cancellationToken);
        if (lines.GroupBy(line => line.OrderLineId).Any(group =>
            before.GetValueOrDefault(group.Key) + group.Sum(line => line.Quantity) > ordered[group.Key].Quantity))
        {
            throw PurchaseRefusals.MoreThanOrdered();
        }
    }

    private PurchaseReceipt Add(
        PurchaseOrder order, PurchaseReceiptKind kind, Guid userId, string? deliveryNote, PurchaseReceipt? source = null,
        string? reason = null)
    {
        var row = new PurchaseReceipt
        {
            Id = Guid.CreateVersion7(),
            TenantId = order.TenantId,
            FacilityId = order.FacilityId,
            OrderId = order.Id,
            VersionNumber = source?.VersionNumber ?? order.CurrentVersion,
            Kind = kind,
            SourceId = source?.Id,
            DeliveryNote = string.IsNullOrWhiteSpace(deliveryNote) ? null : deliveryNote.Trim(),
            Reason = reason,
            RecordedBy = userId,
            RecordedAt = clock.GetUtcNow(),
        };
        context.Add(row);
        return row;
    }

    /// <summary>Takes the parts first, then the stores, then the balances by part and bin, as everybody else does.</summary>
    private async Task BookAsync(
        PurchaseOrder order, PurchaseReceipt row, List<Booking> bookings, StockMovementKind kind,
        CancellationToken cancellationToken)
    {
        var groups = bookings.GroupBy(booking => booking.Line.PartId).OrderBy(group => group.Key).ToList();
        var parts = new Dictionary<Guid, Part>();
        foreach (var group in groups)
        {
            var part = await ledger.HoldPartAsync(group.Key, cancellationToken);
            parts.Add(part.Id, part);
            foreach (var booking in group)
            {
                StockRules.RequireQuantity(
                    $"lines[{booking.Index}].quantity", Math.Abs(booking.Quantity), part.Unit);
            }
        }

        var places = await ledger.HoldPlacesAsync(
            [.. bookings.Select(booking => booking.BinId).Distinct()], cancellationToken);
        foreach (var booking in bookings.Where(booking => booking.Quantity > 0))
        {
            if (!places.TryGetValue(booking.BinId, out var place) || place.WarehouseId != order.WarehouseId)
            {
                throw FieldChecks.NotSupported($"lines[{booking.Index}].binId");
            }

            StockService.RequireOpen(place);
        }

        foreach (var group in groups)
        {
            var balances = await ledger.HoldBalancesAsync(
                parts[group.Key], [.. group.Select(booking => places[booking.BinId]).Distinct()], cancellationToken);
            foreach (var booking in group)
            {
                var balance = balances[booking.BinId];
                if (booking.Quantity < 0)
                {
                    StockService.RequireAvailable(balance, -booking.Quantity);
                }

                var movement = ledger.Move(
                    parts[group.Key], balance, kind, booking.Quantity,
                    new MovementNote(row.RecordedBy, row.Reason ?? order.Number));
                context.Add(new PurchaseReceiptLine
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = row.TenantId,
                    FacilityId = row.FacilityId,
                    ReceiptId = row.Id,
                    OrderId = row.OrderId,
                    VersionNumber = row.VersionNumber,
                    OrderLineId = booking.Line.Id,
                    PartId = booking.Line.PartId,
                    MovementId = movement.Id,
                    Quantity = booking.Quantity,
                    SourceLineId = booking.SourceLineId,
                });
            }
        }
    }

    /// <summary>Works out the state from all receipts. An order whose rest was cancelled stays closed.</summary>
    private async Task<PurchaseChange<PurchaseOrderDetails>> SettleAsync(
        PurchaseOrder order, PurchaseReceipt row, List<Booking> bookings, Dictionary<Guid, PurchaseOrderLine> ordered,
        string audit, Guid userId, PurchaseView view, string location, CancellationToken cancellationToken)
    {
        if (order.State != PurchaseOrderState.Closed)
        {
            var received = await context.ReceivedAsync(ordered.Keys, cancellationToken);
            foreach (var booking in bookings)
            {
                received[booking.Line.Id] = received.GetValueOrDefault(booking.Line.Id) + booking.Quantity;
            }

            var wasAccepted = await context.PurchaseOrderUpdates.AnyAsync(
                update => update.OrderId == order.Id && update.VersionNumber == order.CurrentVersion
                    && update.Kind == PurchaseUpdateKind.Accepted, cancellationToken);
            order.State = PurchaseRules.AfterReceipt(
                received.Values.Any(quantity => quantity > 0),
                ordered.Values.All(line => received.GetValueOrDefault(line.Id) == line.Quantity), wasAccepted);
        }

        order.Version++;
        events.Audit(audit, PurchaseOrder.Subject, order.Id, userId, new { receiptId = row.Id });
        return new(location, token => reader.DescribeAsync(order.Id, view, token), "purchase.more_than_received");
    }

    private static void CheckLines<T>(
        Dictionary<string, string[]> errors, IReadOnlyList<T> lines, Func<T, decimal> quantity)
    {
        if (lines is not { Count: > 0 })
        {
            errors["lines"] = ["required"];
        }
        else if (lines.Count > MostLines)
        {
            errors["lines"] = ["not_supported"];
        }
        else
        {
            for (var index = 0; index < lines.Count; index++)
            {
                if (quantity(lines[index]) <= 0)
                {
                    errors[$"lines[{index}].quantity"] = ["not_supported"];
                }
            }
        }
    }
}
