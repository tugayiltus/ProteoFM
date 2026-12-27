using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Purchasing;

public sealed record PurchaseOrderFilter(
    PurchaseOrderState? State = null, Guid? FacilityId = null, Guid? VendorId = null, Guid? QueueId = null);

/// <summary>What a version costs. Whoever only receives goods does not see it.</summary>
public sealed record PurchaseTotals(string Currency, decimal Net, decimal Tax, decimal Gross);

public sealed record PurchaseOrderItem(
    Guid Id, string Number, PurchaseOrderState State, Guid FacilityId, NamedReference Vendor, NamedReference Warehouse,
    NamedReference? Queue, int CurrentVersion, PurchaseTotals? Totals, DateTimeOffset CreatedAt, int Version);

/// <param name="Received">What lies in the store. Goods that went back do not count.</param>
/// <param name="Price">The price as it was copied into the order. Null for whoever only receives goods.</param>
public sealed record PurchaseOrderLineItem(
    Guid Id, Guid PartId, string Sku, string PartName, PartUnit Unit, Guid? RequestId, Guid? QuoteLineId, decimal Quantity,
    decimal Received, PurchasePrice? Price, decimal? Net, decimal? Tax, decimal? Gross);

public sealed record PurchaseOrderVersionItem(
    int Number, string DeliveryAddress, string InvoiceAddress, string? Note, PurchaseTotals? Totals, string? WrittenBy,
    DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, PurchaseDecision? Decision, string? DecidedBy,
    DateTimeOffset? DecidedAt, string? DecisionReason, IReadOnlyList<PurchaseOrderLineItem> Lines);

public sealed record PurchaseOrderUpdateItem(
    Guid Id, int OrderVersion, PurchaseUpdateKind Kind, PurchaseUpdateSource Source, string? Text, DateOnly? ExpectedOn,
    DateTimeOffset RecordedAt);

/// <param name="Quantity">Negative for goods that left the store again.</param>
/// <param name="Returnable">What is left of the line to send back. Zero for a return and a reversal.</param>
public sealed record PurchaseReceiptLineItem(
    Guid Id, Guid OrderLineId, Guid PartId, NamedReference Bin, decimal Quantity, decimal Returnable, Guid MovementId);

public sealed record PurchaseReceiptItem(
    Guid Id, PurchaseReceiptKind Kind, int OrderVersion, Guid? SourceId, string? DeliveryNote, string? Reason,
    string? RecordedBy, DateTimeOffset RecordedAt, bool MayReverse, IReadOnlyList<PurchaseReceiptLineItem> Lines);

/// <param name="Versions">The current one first. Earlier ones stay with their decisions.</param>
/// <param name="Actions">What the person who reads it can do now.</param>
public sealed record PurchaseOrderDetails(
    PurchaseOrderItem Order, int? SentVersion, DateTimeOffset? SentAt, DateTimeOffset? ClosedAt, string? CloseReason,
    IReadOnlyList<PurchaseOrderVersionItem> Versions, IReadOnlyList<PurchaseOrderUpdateItem> Updates,
    IReadOnlyList<PurchaseReceiptItem> Receipts, IReadOnlyList<PurchaseOrderAction> Actions);

/// <summary>Reads orders with everything that happened to them.</summary>
public sealed class PurchaseOrderReader(ProteoDbContext context, PurchaseGate gate)
{
    public Task<Page<PurchaseOrderItem>> ListAsync(
        ActiveSession active, PurchaseOrderFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return gate.ReadAsync(active, async (view, token) =>
        {
            var rows = context.OrdersFor(view).Where(row =>
                (filter.State == null || row.State == filter.State)
                && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && (filter.VendorId == null || row.VendorId == filter.VendorId)
                && (filter.QueueId == null || row.QueueId == filter.QueueId));
            return new Page<PurchaseOrderItem>(
                await ReadAsync(rows, view, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PurchaseOrderDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        gate.ReadAsync(active, async (view, token) =>
            await context.OrdersFor(view).AnyAsync(row => row.Id == id, token)
                ? await DescribeAsync(id, view, token)
                : throw PurchaseRefusals.NotFound(), cancellationToken);

    /// <summary>Whether somebody had a hand in the current version. Such a person does not decide about it.</summary>
    internal static bool IsOwn(PurchaseOrder order, PurchaseOrderVersion version, Guid userId) =>
        order.CreatedBy == userId || version.CreatedBy == userId || version.SubmittedBy == userId;

    internal async Task<PurchaseOrderDetails> DescribeAsync(
        Guid id, PurchaseView view, CancellationToken cancellationToken)
    {
        var order = await context.PurchaseOrders.AsNoTracking().SingleAsync(row => row.Id == id, cancellationToken);
        var item = (await ReadAsync(
            context.PurchaseOrders.Where(row => row.Id == id), view, 0, 1, cancellationToken))[0];
        var versions = await context.PurchaseOrderVersions.AsNoTracking().Where(row => row.OrderId == id)
            .OrderByDescending(row => row.Number).ToListAsync(cancellationToken);
        var lines = await context.PurchaseOrderLines.AsNoTracking().Where(row => row.OrderId == id)
            .OrderBy(row => row.Position).ToListAsync(cancellationToken);
        var updates = await context.PurchaseOrderUpdates.Where(row => row.OrderId == id)
            .OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id)
            .Select(row => new PurchaseOrderUpdateItem(
                row.Id, row.VersionNumber, row.Kind, row.Source, row.Text, row.ExpectedOn, row.RecordedAt))
            .ToListAsync(cancellationToken);
        var receipts = await context.PurchaseReceipts.AsNoTracking().Where(row => row.OrderId == id)
            .OrderByDescending(row => row.RecordedAt).ThenByDescending(row => row.Id).ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync([.. lines.Select(line => line.Id)], cancellationToken);
        var people = await NamesAsync(versions, receipts, cancellationToken);
        var seesMoney = view.SeesMoney(order.FacilityId);
        return new PurchaseOrderDetails(
            item, order.SentVersion, order.SentAt, order.ClosedAt, order.CloseReason,
            [
                .. versions.Where(row => row.Number == order.CurrentVersion || seesMoney).Select(row =>
                    new PurchaseOrderVersionItem(
                        row.Number, row.DeliveryAddress, row.InvoiceAddress, row.Note, seesMoney ? TotalsOf(row) : null,
                        Name(row.CreatedBy), row.CreatedAt, Name(row.SubmittedBy), row.SubmittedAt, row.Decision,
                        Name(row.DecidedBy), row.DecidedAt, row.DecisionReason,
                        [
                            .. lines.Where(line => line.VersionNumber == row.Number).Select(line => new PurchaseOrderLineItem(
                                line.Id, line.PartId, line.Sku, line.PartName, line.Unit, line.RequestId, line.QuoteLineId,
                                line.Quantity, received.GetValueOrDefault(line.Id), seesMoney ? PriceOf(line) : null,
                                seesMoney ? line.Net : null, seesMoney ? line.Tax : null, seesMoney ? line.Gross : null)),
                        ])),
            ],
            updates, await DescribeAsync(receipts, order.FacilityId, view, Name, cancellationToken),
            ActionsOf(order, versions[0], received.Values.Any(quantity => quantity > 0), view));

        string? Name(Guid? userId) => userId is { } known ? people.GetValueOrDefault(known) : null;
    }

    internal static PurchasePrice PriceOf(PurchaseOrderLine line) => new(
        line.PackSize, line.PackPrice, line.DiscountPercent, line.TaxPercent, line.Carriage, line.DeliveryDays,
        line.VendorCode);

    private static PurchaseTotals TotalsOf(PurchaseOrderVersion row) =>
        new(row.Currency, row.NetTotal, row.TaxTotal, row.GrossTotal);

    private static List<PurchaseOrderAction> ActionsOf(
        PurchaseOrder order, PurchaseOrderVersion version, bool anythingReceived, PurchaseView view) =>
        [
            .. Enum.GetValues<PurchaseOrderAction>().Where(action =>
                PurchaseRules.Allows(order.State, action, anythingReceived) && action switch
                {
                    PurchaseOrderAction.Decide => view.Has(Permission.ApprovePurchases, order.FacilityId)
                        && !IsOwn(order, version, view.UserId),
                    PurchaseOrderAction.Receive => view.Has(Permission.ReceiveStock, order.FacilityId),
                    _ => view.Has(Permission.ManagePurchases, order.FacilityId),
                }),
        ];

    private async Task<List<PurchaseOrderItem>> ReadAsync(
        IQueryable<PurchaseOrder> rows, PurchaseView view, int offset, int size, CancellationToken cancellationToken)
    {
        var found = await (
            from row in rows
            join vendor in context.Vendors on row.VendorId equals vendor.Id
            join store in context.Warehouses on row.WarehouseId equals store.Id
            join version in context.PurchaseOrderVersions
                on new { OrderId = row.Id, Number = row.CurrentVersion } equals new { version.OrderId, version.Number }
            orderby row.Year descending, row.Sequence descending
            select new
            {
                Order = row,
                Current = version,
                Vendor = vendor.Name,
                Store = store.Name,
                Queue = context.PurchaseQueues.Where(queue => queue.Id == row.QueueId).Select(queue => queue.Name)
                    .FirstOrDefault(),
            }).AsNoTracking().Skip(offset).Take(size).ToListAsync(cancellationToken);
        return
        [
            .. found.Select(line =>
            {
                var row = line.Order;
                return new PurchaseOrderItem(
                    row.Id, row.Number, row.State, row.FacilityId, new NamedReference(row.VendorId, line.Vendor),
                    new NamedReference(row.WarehouseId, line.Store),
                    row.QueueId is { } queue && line.Queue is { } name ? new NamedReference(queue, name) : null,
                    row.CurrentVersion, view.SeesMoney(row.FacilityId) ? TotalsOf(line.Current) : null, row.CreatedAt,
                    row.Version);
            }),
        ];
    }

    private async Task<List<PurchaseReceiptItem>> DescribeAsync(
        List<PurchaseReceipt> receipts, Guid facilityId, PurchaseView view, Func<Guid?, string?> name,
        CancellationToken cancellationToken)
    {
        var ids = receipts.Select(row => row.Id).ToArray();
        var lines = await (
            from line in context.PurchaseReceiptLines
            join movement in context.StockMovements on line.MovementId equals movement.Id
            join bin in context.Bins on movement.BinId equals bin.Id
            where ids.Contains(line.ReceiptId)
            orderby line.Id
            select new { Line = line, movement.BinId, bin.Code }).AsNoTracking().ToListAsync(cancellationToken);
        var gone = lines.Where(row => row.Line.SourceLineId is not null)
            .ToLookup(row => row.Line.SourceLineId, row => row.Line.Quantity);
        var mayReceive = view.Has(Permission.ReceiveStock, facilityId);
        return
        [
            .. receipts.Select(row =>
            {
                var own = lines.Where(line => line.Line.ReceiptId == row.Id).ToList();
                return new PurchaseReceiptItem(
                    row.Id, row.Kind, row.VersionNumber, row.SourceId, row.DeliveryNote, row.Reason, name(row.RecordedBy),
                    row.RecordedAt,
                    mayReceive && row.Kind == PurchaseReceiptKind.Receipt && own.All(line => !gone[line.Line.Id].Any()),
                    [
                        .. own.Select(line => new PurchaseReceiptLineItem(
                            line.Line.Id, line.Line.OrderLineId, line.Line.PartId, new NamedReference(line.BinId, line.Code),
                            line.Line.Quantity, Math.Max(0, line.Line.Quantity + gone[line.Line.Id].Sum()),
                            line.Line.MovementId)),
                    ]);
            }),
        ];
    }

    private async Task<Dictionary<Guid, string?>> NamesAsync(
        List<PurchaseOrderVersion> versions, List<PurchaseReceipt> receipts, CancellationToken cancellationToken)
    {
        var ids = versions.SelectMany(row => new[] { row.CreatedBy, row.SubmittedBy, row.DecidedBy }).OfType<Guid>()
            .Concat(receipts.Select(row => row.RecordedBy)).Distinct().ToArray();
        return await context.MemberProfiles.Where(row => ids.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => (string?)row.DisplayName, cancellationToken);
    }
}
