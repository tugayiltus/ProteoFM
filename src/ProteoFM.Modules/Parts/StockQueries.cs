using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>Lists the stock and the ledger of the facilities that a person sees.</summary>
public sealed class StockQueries(ProteoDbContext context, StockReader stock, TimeProvider clock)
{
    public Task<Page<StockItem>> ListAsync(
        ActiveSession active, StockFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var rows = Balances(view, filter);
            return new Page<StockItem>(
                await ReadAsync(rows, view, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// The parts that lie in a store and that no work took out in the last days. A part that came in for the first time since
    /// then is not among them, because nobody can say yet whether it moves. Sensitive work and work of a type that is hidden
    /// from the person count as if they had never taken or returned anything. Otherwise a part that is missing here would tell
    /// of them.
    /// </summary>
    public Task<Page<SlowPartItem>> ListSlowAsync(
        ActiveSession active, int days, Guid? facilityId, Guid? warehouseId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (days is < 1 or > StockRules.LongestSlowDays)
        {
            throw FieldChecks.NotSupported("days");
        }

        var since = clock.GetUtcNow().AddDays(-days);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var unhidden = stock.UnhiddenWork(view);
            var movements = context.StockMovements
                .Where(row => row.WorkOrderId == null || unhidden.Any(work => work.Id == row.WorkOrderId));
            var rows =
                from part in context.Parts
                from store in stock.Warehouses(view.Stock)
                where (facilityId == null || store.FacilityId == facilityId)
                    && (warehouseId == null || store.Id == warehouseId)
                    && context.StockBalances.Any(row =>
                        row.PartId == part.Id && row.WarehouseId == store.Id && row.OnHand > 0)
                    && movements.Any(row =>
                        row.PartId == part.Id && row.WarehouseId == store.Id && row.MovedAt < since)
                    && !movements.Any(row =>
                        row.PartId == part.Id && row.WarehouseId == store.Id && row.Kind == StockMovementKind.Issue
                        && row.MovedAt >= since)
                select new { Part = part, Store = store };
            var found = await rows.OrderBy(row => row.Part.Sku).ThenBy(row => row.Store.Name).ThenBy(row => row.Store.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new SlowPartItem(
                    row.Part.Id, row.Part.Sku, row.Part.Name, row.Part.Unit, row.Store.Id, row.Store.Name,
                    row.Store.FacilityId,
                    context.StockBalances.Where(bin => bin.PartId == row.Part.Id && bin.WarehouseId == row.Store.Id)
                        .Sum(bin => bin.OnHand),
                    movements.Where(line =>
                        line.PartId == row.Part.Id && line.WarehouseId == row.Store.Id
                        && line.Kind == StockMovementKind.Issue)
                        .Max(line => (DateTimeOffset?)line.MovedAt),
                    row.Part.UnitCost, row.Part.Currency)).ToListAsync(token);
            return new Page<SlowPartItem>(
                [.. found.Select(row =>
                    view.SeesCostsAt(row.FacilityId) ? row : row with { UnitCost = null, Currency = null })],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<Page<StockMovementItem>> ListMovementsAsync(
        ActiveSession active, MovementFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var rows = Movements(view, filter);
            return new Page<StockMovementItem>(
                await ReadAsync(rows, view, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    internal IQueryable<StockBalance> Balances(StockView view, StockFilter filter) =>
        stock.Balances(view.Stock).Where(row =>
            (row.OnHand > 0 || filter.PartId != null)
            && (filter.PartId == null || row.PartId == filter.PartId)
            && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
            && (filter.WarehouseId == null || row.WarehouseId == filter.WarehouseId)
            && (filter.BinId == null || row.BinId == filter.BinId));

    internal IQueryable<StockMovement> Movements(StockView view, MovementFilter filter)
    {
        var facilities = view.Stock.FacilityIds;
        var from = filter.From?.ToUniversalTime();
        var until = filter.Until?.ToUniversalTime();
        var known = stock.KnownWork(view);
        var unhidden = stock.UnhiddenWork(view);
        return context.StockMovements.Where(row =>
            (facilities == null || facilities.Contains(row.FacilityId))
            && (filter.PartId == null || row.PartId == filter.PartId)
            && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
            && (filter.WarehouseId == null || row.WarehouseId == filter.WarehouseId)
            && (filter.BinId == null || row.BinId == filter.BinId)
            && (row.WorkOrderId == null || unhidden.Any(work => work.Id == row.WorkOrderId))
            && (filter.WorkOrderId == null
                || (row.WorkOrderId == filter.WorkOrderId && known.Any(work => work.Id == row.WorkOrderId)))
            && (filter.Kind == null || row.Kind == filter.Kind)
            && (from == null || row.MovedAt >= from) && (until == null || row.MovedAt < until));
    }

    /// <summary>The bins in the order of the SKU, the store and the bin.</summary>
    internal async Task<List<StockItem>> ReadAsync(
        IQueryable<StockBalance> rows, StockView view, int offset, int size, CancellationToken cancellationToken)
    {
        var found = await (
            from row in rows
            join part in context.Parts on row.PartId equals part.Id
            join bin in context.Bins on row.BinId equals bin.Id
            join store in context.Warehouses on row.WarehouseId equals store.Id
            orderby part.Sku, store.Name, bin.Code, row.Id
            select new StockItem(
                part.Id, part.Sku, part.Name, part.Unit, bin.Id, bin.Code, store.Id, store.Name, row.FacilityId,
                row.OnHand, row.Reserved, part.UnitCost, part.Currency))
            .Skip(offset).Take(size).ToListAsync(cancellationToken);
        return [.. found.Select(row =>
            view.SeesCostsAt(row.FacilityId) ? row : row with { UnitCost = null, Currency = null })];
    }

    /// <summary>The lines of the ledger, the latest first. They name only the work that the person sees.</summary>
    internal async Task<List<StockMovementItem>> ReadAsync(
        IQueryable<StockMovement> rows, StockView view, int offset, int size, CancellationToken cancellationToken)
    {
        var known = stock.KnownWork(view);
        var found = await (
            from row in rows
            join part in context.Parts on row.PartId equals part.Id
            join bin in context.Bins on row.BinId equals bin.Id
            join store in context.Warehouses on row.WarehouseId equals store.Id
            orderby row.MovedAt descending, row.Id descending
            select new
            {
                Movement = row,
                part.Sku,
                PartName = part.Name,
                part.Unit,
                Bin = bin.Code,
                Store = store.Name,
                Returned = context.StockMovements.Where(back => back.ReturnsId == row.Id).Sum(back => back.Quantity),
                Work = known.Where(work => work.Id == row.WorkOrderId)
                    .Select(work => new { work.Year, work.Sequence }).FirstOrDefault(),
                Person = context.MemberProfiles.Where(profile => profile.UserId == row.MovedBy)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            }).Skip(offset).Take(size).ToListAsync(cancellationToken);
        return [.. found.Select(row =>
        {
            var line = row.Movement;
            var costs = view.SeesCostsAt(line.FacilityId);
            return new StockMovementItem(
                line.Id, line.Kind, line.PartId, row.Sku, row.PartName, row.Unit, line.BinId, row.Bin, line.WarehouseId,
                row.Store, line.FacilityId, line.Quantity, line.OnHandAfter, row.Returned, line.Reason, line.TransferId,
                line.ReturnsId, row.Work is null ? null : line.WorkOrderId,
                row.Work is { } work
                    ? string.Create(CultureInfo.InvariantCulture, $"{work.Year}-{work.Sequence:D5}")
                    : null,
                costs ? line.UnitCost : null, costs ? line.Currency : null, row.Person, line.MovedAt);
        })];
    }

    /// <summary>What a write answers: the bin as it is now, and the line it wrote.</summary>
    internal async Task<StockChange> DescribeAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, StockBalance balance, StockMovement? movement,
        CancellationToken cancellationToken)
    {
        var view = StockView.Of(grants, userId);
        var item = await ReadAsync(
            context.StockBalances.Where(row => row.Id == balance.Id), view, 0, 1, cancellationToken);
        var lines = movement is null
            ? []
            : await ReadAsync(
                context.StockMovements.Where(row => row.Id == movement.Id), view, 0, 1, cancellationToken);
        return new StockChange(item[0], lines.FirstOrDefault());
    }
}
