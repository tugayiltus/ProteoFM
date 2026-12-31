using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Purchasing;

/// <summary>What one store has of a part.</summary>
/// <param name="Reserved">What open reservations hold. It still lies in the store.</param>
/// <param name="Available">On hand less reserved.</param>
/// <param name="Source">The other system that keeps these quantities. Null when ProteoFM keeps them itself.</param>
/// <param name="LastReconciledAt">When the last list of that system came. Null without a source or before the first one.</param>
public sealed record PartStore(
    Guid WarehouseId, string Name, Guid FacilityId, bool IsActive, decimal OnHand, decimal Reserved, decimal Available,
    string? Source, DateTimeOffset? LastReconciledAt);

/// <param name="Quantity">What came with this receipt and did not go back.</param>
/// <param name="UnitPrice">With discount and carriage and without tax. Null when the person may not see prices.</param>
public sealed record PartPurchase(
    Guid OrderId, string OrderNumber, NamedReference Vendor, Guid FacilityId, DateTimeOffset ReceivedAt, decimal Quantity,
    decimal? UnitPrice, string? Currency);

public enum SupplyWay
{
    /// <summary>From another store that has the part.</summary>
    Transfer,

    /// <summary>From a vendor.</summary>
    Purchase,
}

/// <summary>A way to get what is missing. It is an offer: nothing is moved or ordered by it.</summary>
/// <param name="WarehouseId">The store that gives the part. Null for a purchase.</param>
/// <param name="IsAllowed">
/// Whether the person may take this way. A transfer never, while another system keeps the quantities of one of the stores.
/// </param>
public sealed record SupplyOption(
    SupplyWay Way, Guid? WarehouseId, string? WarehouseName, Guid? FacilityId, decimal Quantity, bool IsAllowed);

/// <param name="Missing">What the store lacks of the quantity.</param>
/// <param name="Options">Transfers first, those of the same site before the others. A purchase only for the rest.</param>
public sealed record SupplyNeed(
    Guid WarehouseId, decimal Quantity, decimal Available, decimal Missing, IReadOnlyList<SupplyOption> Options);

/// <param name="Stores">The stores of the sites that the person sees, also empty ones that had the part before.</param>
/// <param name="Vendors">The vendors in use that deliver the part. Null when the person may not see vendors.</param>
/// <param name="LastPurchase">The last receipt of an order that the person sees, unless all of it went back.</param>
/// <param name="SeesPurchases">False when the person sees no orders at all, so a missing purchase says nothing.</param>
/// <param name="Movements">The last ten lines of the ledger that the person sees, the latest first.</param>
/// <param name="Need">Only when the question names a store and a quantity.</param>
public sealed record PartSupplyDetails(
    Guid PartId, PartUnit Unit, IReadOnlyList<PartStore> Stores, IReadOnlyList<NamedReference>? Vendors,
    PartPurchase? LastPurchase, bool SeesPurchases, IReadOnlyList<StockMovementItem> Movements, SupplyNeed? Need);

/// <summary>
/// Says where a part is, who delivers it and how to get what is missing. It only reads: the transfer and the purchase stay
/// steps of a person (ADR-0075).
/// </summary>
public sealed class PartSupplyService(ProteoDbContext context, StockReader stock, StockQueries queries)
{
    private const int LastMovements = 10;

    /// <param name="active">The session.</param>
    /// <param name="partId">The part.</param>
    /// <param name="warehouseId">The store that needs the part. Together with the quantity.</param>
    /// <param name="quantity">What is needed there, in the unit of the part.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    public Task<PartSupplyDetails> GetAsync(
        ActiveSession active, Guid partId, Guid? warehouseId, decimal? quantity, CancellationToken cancellationToken)
    {
        if (warehouseId is null != quantity is null)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]>
            {
                [warehouseId is null ? "warehouseId" : "quantity"] = ["required"],
            });
        }

        return stock.ReadAsync(active, async (view, token) =>
        {
            var part = await context.Parts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == partId, token)
                ?? throw StockReader.NotFound();
            var stores = await ReadStoresAsync(partId, view, token);
            var need = warehouseId is { } store && quantity is { } wanted
                ? await DescribeNeedAsync(part, store, wanted, stores, view, token)
                : null;
            var purchases = new PurchaseView(view.Grants, view.UserId);
            return new PartSupplyDetails(
                part.Id, part.Unit, stores, await ReadVendorsAsync(partId, view, token),
                await ReadLastPurchaseAsync(partId, purchases, view, token),
                purchases.HasAny(Permission.ManagePurchases, Permission.ApprovePurchases, Permission.ReceiveStock),
                await queries.ReadAsync(
                    queries.Movements(view, new MovementFilter(PartId: partId)), view, 0, LastMovements, token),
                need);
        }, cancellationToken);
    }

    private async Task<List<PartStore>> ReadStoresAsync(Guid partId, StockView view, CancellationToken cancellationToken)
    {
        var sums = await stock.Balances(view.Stock).Where(row => row.PartId == partId).GroupBy(row => row.WarehouseId)
            .Select(bins => new { bins.Key, OnHand = bins.Sum(row => row.OnHand), Reserved = bins.Sum(row => row.Reserved) })
            .ToDictionaryAsync(row => row.Key, cancellationToken);
        var ids = sums.Keys.ToArray();
        var stores = await context.Warehouses.Where(row => ids.Contains(row.Id)).OrderBy(row => row.Name)
            .ThenBy(row => row.Id).AsNoTracking().ToListAsync(cancellationToken);
        var sources = await context.SourcesOfAsync(partId, ids, cancellationToken);
        return stores.ConvertAll(row => new PartStore(
            row.Id, row.Name, row.FacilityId, row.IsActive, sums[row.Id].OnHand, sums[row.Id].Reserved,
            sums[row.Id].OnHand - sums[row.Id].Reserved, sources.GetValueOrDefault(row.Id)?.Name,
            sources.GetValueOrDefault(row.Id)?.LastReconciledAt));
    }

    private async Task<SupplyNeed> DescribeNeedAsync(
        Part part, Guid warehouseId, decimal quantity, List<PartStore> stores, StockView view,
        CancellationToken cancellationToken)
    {
        StockRules.RequireQuantity("quantity", quantity, part.Unit);
        var target = await stock.Warehouses(view.Stock).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == warehouseId, cancellationToken)
            ?? throw FieldChecks.NotSupported("warehouseId");
        var available = stores.Find(store => store.WarehouseId == warehouseId)?.Available ?? 0;
        var missing = decimal.Max(quantity - available, 0);
        var rest = missing;
        var options = new List<SupplyOption>();
        var isOurs = (await context.SourcesOfAsync(part.Id, [warehouseId], cancellationToken)).Count == 0;
        foreach (var store in stores.Where(store => store.WarehouseId != warehouseId && store.Available > 0)
            .OrderByDescending(store => store.FacilityId == target.FacilityId).ThenByDescending(store => store.Available))
        {
            if (rest == 0)
            {
                break;
            }

            var given = decimal.Min(rest, store.Available);
            rest -= given;
            options.Add(new SupplyOption(
                SupplyWay.Transfer, store.WarehouseId, store.Name, store.FacilityId, given,
                target.IsActive && isOurs && store.Source is null && MayAt(Permission.TransferStock, store.FacilityId)
                    && MayAt(Permission.TransferStock, target.FacilityId)));
        }

        if (rest > 0)
        {
            options.Add(new SupplyOption(
                SupplyWay.Purchase, WarehouseId: null, WarehouseName: null, FacilityId: null, rest,
                target.IsActive && part.IsActive && MayAt(Permission.RequestPurchases, target.FacilityId)));
        }

        return new SupplyNeed(warehouseId, quantity, available, missing, options);

        bool MayAt(Permission permission, Guid facilityId) => AccessRules.IsAllowed(view.Grants, permission, facilityId);
    }

    private async Task<IReadOnlyList<NamedReference>?> ReadVendorsAsync(
        Guid partId, StockView view, CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(view.Grants, Permission.ViewVendors) is { } scope
            ? await context.VendorsIn(scope)
                .Where(row => row.IsActive
                    && context.VendorParts.Any(link => link.VendorId == row.Id && link.PartId == partId))
                .OrderBy(row => row.Name).ThenBy(row => row.Id).Select(row => new NamedReference(row.Id, row.Name))
                .ToListAsync(cancellationToken)
            : null;

    private async Task<PartPurchase?> ReadLastPurchaseAsync(
        Guid partId, PurchaseView purchases, StockView view, CancellationToken cancellationToken)
    {
        var sites = view.Stock.FacilityIds;
        var orders = context.OrdersFor(purchases);
        var backs = context.PurchaseReceiptLines.Where(row => row.SourceLineId != null);
        var arrived = context.PurchaseReceiptLines.Where(row =>
            row.PartId == partId && row.SourceLineId == null && (sites == null || sites.Contains(row.FacilityId))
            && row.Quantity + backs.Where(back => back.SourceLineId == row.Id).Sum(back => back.Quantity) > 0);
        var last = await (
            from line in arrived
            join receipt in context.PurchaseReceipts on line.ReceiptId equals receipt.Id
            join order in orders on line.OrderId equals order.Id
            join vendor in context.Vendors on order.VendorId equals vendor.Id
            join version in context.PurchaseOrderVersions
                on new { line.OrderId, Number = line.VersionNumber } equals new { version.OrderId, version.Number }
            join ordered in context.PurchaseOrderLines on line.OrderLineId equals ordered.Id
            orderby receipt.RecordedAt descending, line.Id descending
            select new
            {
                Order = order,
                Vendor = vendor.Name,
                Line = ordered,
                version.Currency,
                receipt.RecordedAt,
                receipt.Id,
            }).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (last is null)
        {
            return null;
        }

        // One line of an order can go into several bins.
        var bins = await arrived.Where(row => row.ReceiptId == last.Id && row.OrderLineId == last.Line.Id)
            .Select(row => row.Quantity + backs.Where(back => back.SourceLineId == row.Id).Sum(back => back.Quantity))
            .ToListAsync(cancellationToken);
        var seesMoney = purchases.SeesMoney(last.Order.FacilityId);
        return new PartPurchase(
            last.Order.Id, last.Order.Number, new NamedReference(last.Order.VendorId, last.Vendor), last.Order.FacilityId,
            last.RecordedAt, bins.Sum(),
            seesMoney ? PurchaseMoney.UnitPrice(last.Line.Net, last.Line.Quantity) : null, seesMoney ? last.Currency : null);
    }
}
