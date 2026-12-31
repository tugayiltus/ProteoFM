using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Costs;

/// <summary>What one order line will still cost, on its way or in the store.</summary>
/// <param name="ExpectedOn">The day at the site that decides the month. Never before today.</param>
/// <param name="FacilityId">The site that bears it: the one of the order, or the one where received goods lie.</param>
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
        var stored = await ReadStoredAsync(sites, unused, seen, cancellationToken);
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
                    .ThenBy(line => line.IsReceived).ThenBy(line => line.FacilityId),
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

    /// <summary>
    /// What lies in the stores and came by an order, for each site and line of an order. A part that one of the sites has is
    /// read at all sites, because its goods can have come from another one.
    /// </summary>
    private async Task<Dictionary<(Guid FacilityId, Guid OrderLineId), decimal>> UnusedAsync(
        Guid[] sites, CancellationToken cancellationToken)
    {
        var parts = await context.StockBalances
            .Where(row => sites.Contains(row.FacilityId) && row.OnHand > 0
                && context.PurchaseReceiptLines.Any(line => line.PartId == row.PartId))
            .Select(row => row.PartId).Distinct().ToArrayAsync(cancellationToken);
        if (parts.Length == 0)
        {
            return [];
        }

        var stock = await context.StockBalances.Where(row => parts.Contains(row.PartId) && row.OnHand > 0)
            .GroupBy(row => new { row.PartId, row.FacilityId })
            .Select(group => new { group.Key, OnHand = group.Sum(row => row.OnHand) }).ToListAsync(cancellationToken);
        var movements = await ReadMovementsAsync(parts, cancellationToken);
        return stock.GroupBy(row => row.Key.PartId)
            .SelectMany(part => BudgetMath.Unused(
                part.ToDictionary(row => row.Key.FacilityId, row => row.OnHand), movements[part.Key]))
            .ToDictionary(row => row.Key, row => row.Value);
    }

    /// <summary>The movements that tell which goods lie at which site, for each part.</summary>
    private async Task<ILookup<Guid, GoodsMovement>> ReadMovementsAsync(Guid[] parts, CancellationToken cancellationToken)
    {
        // Goods that went back to the vendor count as if they never came, so the lines that take them away are left out.
        var gone = context.PurchaseReceiptLines.Where(row => row.SourceLineId != null);
        var rows = await context.StockMovements
            .Where(row => parts.Contains(row.PartId)
                && (row.Kind == StockMovementKind.Receipt || row.Kind == StockMovementKind.Count
                    || row.Kind == StockMovementKind.TransferIn || row.Kind == StockMovementKind.TransferOut))
            .Select(row => new
            {
                row.Id,
                row.PartId,
                row.FacilityId,
                row.Kind,
                row.Quantity,
                row.MovedAt,
                row.TransferId,
                Line = context.PurchaseReceiptLines.Where(line => line.MovementId == row.Id)
                    .Select(line => new
                    {
                        line.OrderLineId,
                        Gone = gone.Where(back => back.SourceLineId == line.Id).Sum(back => back.Quantity),
                    }).FirstOrDefault(),
            }).ToListAsync(cancellationToken);
        var givers = rows.Where(row => row.Kind == StockMovementKind.TransferOut)
            .ToDictionary(row => row.TransferId!.Value, row => row.FacilityId);

        // A shelf that gives to another one of the same site brings nothing new to the site.
        var transfers = rows.Where(row => row.Kind == StockMovementKind.TransferIn)
            .Select(row => (Row: row, Giver: givers[row.TransferId!.Value]))
            .Where(transfer => transfer.Giver != transfer.Row.FacilityId).ToList();
        var given = transfers.Select(transfer => transfer.Row.PartId).Distinct().ToArray();

        // Which goods a site gave away depends on what it had used until then.
        var used = await context.StockMovements
            .Where(row => given.Contains(row.PartId)
                && (row.Kind == StockMovementKind.Issue || row.Kind == StockMovementKind.Return))
            .Select(row => new { row.Id, row.PartId, row.FacilityId, row.Quantity, row.MovedAt }).ToListAsync(cancellationToken);
        return rows.Where(row => row.Kind is StockMovementKind.Receipt or StockMovementKind.Count)
            .Select(row => (row.PartId, Movement: new GoodsMovement(
                row.Id, row.MovedAt, row.FacilityId, row.Quantity + (row.Line?.Gone ?? 0), IsArrival: row.Quantity > 0,
                row.Line?.OrderLineId)))
            .Concat(transfers.Select(transfer => (transfer.Row.PartId, Movement: new GoodsMovement(
                transfer.Row.Id, transfer.Row.MovedAt, transfer.Row.FacilityId, transfer.Row.Quantity, IsArrival: true,
                FromFacilityId: transfer.Giver))))
            .Concat(used.Select(row => (row.PartId, Movement: new GoodsMovement(
                row.Id, row.MovedAt, row.FacilityId, row.Quantity, IsArrival: false))))
            .ToLookup(row => row.PartId, row => row.Movement);
    }

    private async Task<List<(OpenCommitment Line, bool IsSeen)>> ReadStoredAsync(
        Guid[] sites, Dictionary<(Guid FacilityId, Guid OrderLineId), decimal> unused, IQueryable<PurchaseOrder> seen,
        CancellationToken cancellationToken)
    {
        var ids = unused.Keys.Where(key => sites.Contains(key.FacilityId)).Select(key => key.OrderLineId).Distinct().ToArray();
        var places = unused.ToLookup(row => row.Key.OrderLineId, row => (row.Key.FacilityId, Quantity: row.Value));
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
        var stored = new List<(OpenCommitment Line, bool IsSeen)>();
        foreach (var row in found)
        {
            // Each site gets the step of a rounded sum, so goods that move between sites change no total by a cent.
            var before = 0m;
            foreach (var (facilityId, quantity) in places[row.Line.Id].OrderBy(place => place.FacilityId))
            {
                var amount = Worth(before + quantity) - Worth(before);
                before += quantity;
                if (sites.Contains(facilityId))
                {
                    stored.Add((new OpenCommitment(
                        row.Order.Id, row.Order.Number, row.Line.Id, facilityId, row.Line.PartId, row.Line.PartName,
                        IsReceived: true, quantity, amount,
                        row is { UnitCost: not null, PartCurrency: { } own } ? own : row.Currency, default), row.IsSeen));
                }
            }

            decimal Worth(decimal quantity) => row is { UnitCost: { } price, PartCurrency: not null }
                ? PurchaseMoney.Round(price * quantity)
                : PurchaseMoney.Share(row.Line.Net, quantity, row.Line.Quantity);
        }

        return stored;
    }
}
