using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Costs;

/// <summary>What one order line will still cost, on its way or in the store.</summary>
/// <param name="ExpectedOn">The day at the site that decides the month. Never before today.</param>
/// <param name="IsReceived">The goods lie in the store and no work used them.</param>
/// <param name="Quantity">In the unit of the part.</param>
public sealed record OpenCommitment(
    Guid OrderId, string OrderNumber, Guid OrderLineId, Guid FacilityId, Guid PartId, string PartName, bool IsReceived,
    decimal Quantity, decimal Amount, string Currency, DateOnly ExpectedOn);

/// <param name="HiddenAt">The sites with open orders that the person may not see.</param>
internal sealed record OpenCommitments(IReadOnlyList<OpenCommitment> Lines, IReadOnlySet<Guid> HiddenAt);

/// <summary>
/// The money that is bound and not yet an expense. An ordered part becomes an expense when work uses it (ADR-0068), so its
/// order is open until then: first at the price of the order, and after the delivery at the price at which its use will be
/// counted. The step from the store to the work so moves money from here to the actual cost and changes no sum (ADR-0075).
/// </summary>
public sealed class BudgetCommitments(ProteoDbContext context, TimeProvider clock)
{
    private static readonly PurchaseOrderState[] Binding =
    [
        PurchaseOrderState.Approved, PurchaseOrderState.Sent, PurchaseOrderState.Accepted,
        PurchaseOrderState.PartlyReceived, PurchaseOrderState.Received, PurchaseOrderState.Closed,
    ];

    internal async Task<OpenCommitments> ReadAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, IReadOnlyCollection<Guid> facilityIds,
        CancellationToken cancellationToken)
    {
        var sites = facilityIds.ToArray();
        var seen = context.OrdersFor(new PurchaseView(grants, userId));
        var rows = await (
            from order in context.PurchaseOrders
            where sites.Contains(order.FacilityId) && Binding.Contains(order.State)
            join version in context.PurchaseOrderVersions
                on new { OrderId = order.Id, Number = order.CurrentVersion } equals new { version.OrderId, version.Number }
            join line in context.PurchaseOrderLines
                on new { version.OrderId, VersionNumber = version.Number } equals new { line.OrderId, line.VersionNumber }
            select new
            {
                Order = order,
                Line = line,
                version.Currency,
                version.DecidedAt,
                IsSeen = seen.Any(one => one.Id == order.Id),
                ExpectedOn = context.PurchaseOrderUpdates
                    .Where(update => update.OrderId == order.Id && update.VersionNumber == order.CurrentVersion
                        && update.ExpectedOn != null)
                    .OrderByDescending(update => update.RecordedAt).Select(update => update.ExpectedOn).FirstOrDefault(),
            }).AsNoTracking().ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync([.. rows.Select(row => row.Line.Id)], cancellationToken);
        var unused = await UnusedAsync(sites, cancellationToken);

        // Goods of an earlier version of an order lie in the store like all others, so their lines are read apart.
        var stored = await ReadStoredAsync(unused, seen, cancellationToken);
        var today = await TodayAsync(sites, cancellationToken);
        var lines = stored.Where(row => row.IsSeen).Select(row => row.Line with { ExpectedOn = today[row.Line.FacilityId].Day })
            .ToList();
        var hiddenAt = stored.Where(row => !row.IsSeen).Select(row => row.Line.FacilityId).ToHashSet();
        foreach (var row in rows.Where(row => row.Order.State is not (PurchaseOrderState.Received or PurchaseOrderState.Closed)))
        {
            var arrived = received.GetValueOrDefault(row.Line.Id);
            var open = row.Line.Quantity - arrived;
            if (open <= 0)
            {
                continue;
            }

            if (!row.IsSeen)
            {
                hiddenAt.Add(row.Order.FacilityId);
                continue;
            }

            var (day, zone) = today[row.Order.FacilityId];
            var decided = zone.DayOf(row.DecidedAt ?? row.Order.CreatedAt);
            var expected = row.ExpectedOn ?? decided.AddDays(row.Line.DeliveryDays ?? 0);
            lines.Add(new OpenCommitment(
                row.Order.Id, row.Order.Number, row.Line.Id, row.Order.FacilityId, row.Line.PartId, row.Line.PartName,
                IsReceived: false, open,
                row.Line.Net - PurchaseMoney.Share(row.Line.Net, arrived, row.Line.Quantity), row.Currency,
                expected < day ? day : expected));
        }

        return new OpenCommitments(
            [
                .. lines.Where(line => line.Amount > 0).OrderBy(line => line.ExpectedOn)
                    .ThenBy(line => line.OrderNumber, StringComparer.Ordinal).ThenBy(line => line.OrderLineId)
                    .ThenBy(line => line.IsReceived),
            ], hiddenAt);
    }

    /// <summary>The day at each site.</summary>
    internal async Task<Dictionary<Guid, (DateOnly Day, TimeZoneInfo Zone)>> TodayAsync(
        IReadOnlyCollection<Guid> facilityIds, CancellationToken cancellationToken)
    {
        var sites = facilityIds.ToArray();
        var now = clock.GetUtcNow();
        return (await context.Facilities.Where(row => sites.Contains(row.Id)).Select(row => new { row.Id, row.TimeZone })
            .ToListAsync(cancellationToken)).ToDictionary(row => row.Id, row =>
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(row.TimeZone);
                return (zone.DayOf(now), zone);
            });
    }

    /// <summary>What lies in the stores of the sites and came by an order, for each line of an order.</summary>
    private async Task<Dictionary<Guid, decimal>> UnusedAsync(Guid[] sites, CancellationToken cancellationToken)
    {
        var ordered = context.PurchaseReceiptLines.Where(row => sites.Contains(row.FacilityId));
        var stock = await context.StockBalances
            .Where(row => sites.Contains(row.FacilityId) && row.OnHand > 0
                && ordered.Any(line => line.PartId == row.PartId && line.FacilityId == row.FacilityId))
            .GroupBy(row => new { row.FacilityId, row.PartId })
            .Select(group => new { group.Key, OnHand = group.Sum(row => row.OnHand) }).ToListAsync(cancellationToken);
        if (stock.Count == 0)
        {
            return [];
        }

        var parts = stock.Select(row => row.Key.PartId).Distinct().ToArray();
        var gone = context.PurchaseReceiptLines.Where(row => row.SourceLineId != null);

        // A shelf that gives to another one of the same site brings nothing new to the site.
        var arrivals = await context.StockMovements
            .Where(row => sites.Contains(row.FacilityId) && parts.Contains(row.PartId) && row.Quantity > 0
                && (row.Kind == StockMovementKind.Receipt || row.Kind == StockMovementKind.Count
                    || (row.Kind == StockMovementKind.TransferIn && !context.StockMovements.Any(other =>
                        other.TransferId == row.TransferId && other.Kind == StockMovementKind.TransferOut
                        && other.FacilityId == row.FacilityId))))
            .Select(row => new
            {
                Site = new { row.FacilityId, row.PartId },
                row.Quantity,
                row.MovedAt,
                Line = context.PurchaseReceiptLines.Where(line => line.MovementId == row.Id)
                    .Select(line => new
                    {
                        line.OrderLineId,
                        Gone = gone.Where(back => back.SourceLineId == line.Id).Sum(back => back.Quantity),
                    }).FirstOrDefault(),
            }).ToListAsync(cancellationToken);
        var bySite = arrivals.ToLookup(
            row => row.Site, row => new GoodsArrival(row.Line?.OrderLineId, row.Quantity + (row.Line?.Gone ?? 0), row.MovedAt));
        return stock.SelectMany(row => BudgetMath.Unused(row.OnHand, bySite[new { row.Key.FacilityId, row.Key.PartId }]))
            .ToDictionary(row => row.Key, row => row.Value);
    }

    private async Task<List<(OpenCommitment Line, bool IsSeen)>> ReadStoredAsync(
        Dictionary<Guid, decimal> unused, IQueryable<PurchaseOrder> seen, CancellationToken cancellationToken)
    {
        var ids = unused.Keys.ToArray();
        var found = await (
            from line in context.PurchaseOrderLines
            where ids.Contains(line.Id)
            join order in context.PurchaseOrders on line.OrderId equals order.Id
            join version in context.PurchaseOrderVersions
                on new { line.OrderId, Number = line.VersionNumber } equals new { version.OrderId, version.Number }
            join part in context.Parts on line.PartId equals part.Id
            select new
            {
                Order = order,
                Line = line,
                version.Currency,
                part.UnitCost,
                PartCurrency = part.Currency,
                IsSeen = seen.Any(one => one.Id == order.Id),
            }).AsNoTracking().ToListAsync(cancellationToken);
        return found.ConvertAll(row =>
        {
            var quantity = unused[row.Line.Id];
            var (amount, currency) = row is { UnitCost: { } price, PartCurrency: { } own }
                ? (PurchaseMoney.Round(price * quantity), own)
                : (PurchaseMoney.Share(row.Line.Net, quantity, row.Line.Quantity), row.Currency);
            return (new OpenCommitment(
                row.Order.Id, row.Order.Number, row.Line.Id, row.Order.FacilityId, row.Line.PartId, row.Line.PartName,
                IsReceived: true, quantity, amount, currency, default), row.IsSeen);
        });
    }
}
