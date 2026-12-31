using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Parts;

/// <summary>
/// The parts of work. Whoever plans the work or does it says what it needs, and holds parts for it. Whoever issues stock
/// hands out what is held, so that nobody takes what belongs to other work.
/// </summary>
public sealed class WorkPartService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, StockLedger ledger, StockReader stock,
    StockQueries queries, CostRecorder costs, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<WorkParts> ReadAsync(ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) => await DescribeAsync(
            await workOrders.FindAsync(grants, active.UserId, workOrderId, token), grants, active.UserId, token),
            cancellationToken);
    }

    public Task<Page<ReservationItem>> ListReservationsAsync(
        ActiveSession active, ReservationFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var facilities = view.Stock.FacilityIds;
            var known = stock.KnownWork(view);
            var unhidden = stock.UnhiddenWork(view);
            var rows = context.StockReservations.Where(row =>
                (facilities == null || facilities.Contains(row.FacilityId))
                && unhidden.Any(work => work.Id == row.WorkOrderId)
                && (filter.WorkOrderId == null
                    || (row.WorkOrderId == filter.WorkOrderId && known.Any(work => work.Id == row.WorkOrderId)))
                && (filter.PartId == null || row.PartId == filter.PartId)
                && (filter.WarehouseId == null || row.WarehouseId == filter.WarehouseId)
                && (filter.IsOpen == null || (row.ClosedAt == null) == filter.IsOpen));
            return new Page<ReservationItem>(
                await ReadAsync(rows, view, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The numbered pieces that work took, the newest first. It is the history of a piece as well.</summary>
    public Task<Page<SerialUseItem>> ListSerialsAsync(
        ActiveSession active, SerialFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var serial = string.IsNullOrWhiteSpace(filter.Serial) ? null : PartService.Normalize(filter.Serial);
        if (!FieldChecks.CanBeStored(serial))
        {
            throw FieldChecks.NotSupported("serial");
        }

        return stock.ReadAsync(active, async (view, token) =>
        {
            var facilities = view.Stock.FacilityIds;
            var known = stock.KnownWork(view);
            var unhidden = stock.UnhiddenWork(view);
            var rows =
                from use in context.SerialUses
                join issue in context.StockMovements on use.IssueId equals issue.Id
                where (facilities == null || facilities.Contains(use.FacilityId))
                    && unhidden.Any(work => work.Id == issue.WorkOrderId)
                    && (filter.WorkOrderId == null
                        || (issue.WorkOrderId == filter.WorkOrderId && known.Any(work => work.Id == issue.WorkOrderId)))
                    && (filter.PartId == null || use.PartId == filter.PartId)
                    && (serial == null || use.Serial == serial)
                    && (filter.IsOut == null || (use.ReturnId == null) == filter.IsOut)
                select new { Use = use, Issue = issue };
            var found = await (
                from row in rows
                join part in context.Parts on row.Use.PartId equals part.Id
                orderby row.Issue.MovedAt descending, row.Use.Serial, row.Use.Id
                select new
                {
                    row.Use,
                    row.Issue.MovedAt,
                    part.Sku,
                    part.Name,
                    Work = known.Where(work => work.Id == row.Issue.WorkOrderId)
                        .Select(work => new { work.Id, work.Year, work.Sequence }).FirstOrDefault(),
                    ReturnedAt = context.StockMovements.Where(line => line.Id == row.Use.ReturnId)
                        .Select(line => (DateTimeOffset?)line.MovedAt).FirstOrDefault(),
                }).AsNoTracking().Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<SerialUseItem>(
                [.. found.Select(row => new SerialUseItem(
                    row.Use.Id, row.Use.PartId, row.Sku, row.Name, row.Use.Serial, row.Work?.Id,
                    row.Work is { } work ? NumberOf(work.Year, work.Sequence) : null, row.Use.IssueId, row.MovedAt,
                    row.ReturnedAt))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Says how much of a part the work needs. It holds nothing yet.</summary>
    public Task<WorkParts> SetNeedAsync(
        ActiveSession active, Guid workOrderId, Guid partId, PartNeedChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var work = await HoldPlannedWorkAsync(workOrderId, grants, active.UserId, token);
            var part = await ledger.HoldPartAsync(partId, token);
            StockRules.RequireQuantity("quantity", change.Quantity, part.Unit, mayBeZero: true);
            var need = await context.PartNeeds.SingleOrDefaultAsync(
                row => row.WorkOrderId == workOrderId && row.PartId == partId, token);
            if ((need?.Version ?? 0) != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            var now = clock.GetUtcNow();
            if (need is null)
            {
                StockService.RequireActive(part);
                context.Add(new PartNeed
                {
                    TenantId = active.TenantId,
                    WorkOrderId = workOrderId,
                    PartId = partId,
                    Quantity = change.Quantity,
                    ChangedBy = active.UserId,
                    ChangedAt = now,
                });
            }
            else
            {
                need.Quantity = change.Quantity;
                need.ChangedBy = active.UserId;
                need.ChangedAt = now;
                need.Version++;
            }

            events.Audit(
                "work_order.part_needed", WorkOrder.Subject, workOrderId, active.UserId,
                new { partId, quantity = change.Quantity });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await DescribeAsync(work, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Holds parts of a bin for work of the same facility. For the last unit exactly one request wins.</summary>
    public Task<ReservationItem> ReserveAsync(
        ActiveSession active, NewReservation reservation, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(reservation);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var work = await HoldPlannedWorkAsync(reservation.WorkOrderId, grants, active.UserId, token);
            var part = await ledger.HoldPartAsync(reservation.PartId, token);
            StockService.RequireActive(part);
            StockRules.RequireQuantity("quantity", reservation.Quantity, part.Unit);
            var places = await ledger.HoldPlacesAsync([reservation.BinId], token);
            var place = StockService.PlaceOf(places, reservation.BinId, new AccessScope([work.FacilityId]), "binId");
            var balance = (await ledger.HoldReservableAsync(part, [place], token))[place.BinId];
            StockService.RequireAvailable(balance, reservation.Quantity);
            balance.Reserved += reservation.Quantity;
            var row = new StockReservation
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                WorkOrderId = work.Id,
                PartId = part.Id,
                BinId = place.BinId,
                WarehouseId = place.WarehouseId,
                FacilityId = place.FacilityId,
                Quantity = reservation.Quantity,
                Remaining = reservation.Quantity,
                CreatedBy = active.UserId,
                CreatedAt = ledger.Touch(balance),
            };
            context.Add(row);
            events.Audit("stock.reserved", StockReservation.Subject, row.Id, active.UserId, new { workOrderId = work.Id });
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveChangesAsync(token);
            return await ReadOneAsync(row.Id, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Gives back what is still held. What was issued stays used.</summary>
    public Task<ReservationItem> ReleaseAsync(
        ActiveSession active, Guid id, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var seen = workOrders.Visible(grants, active.UserId);
            var workOrderId = await context.StockReservations
                .Where(row => row.Id == id && seen.Any(work => work.Id == row.WorkOrderId))
                .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(token) ?? throw StockReader.NotFound();
            await context.LockWorkOrderAsync(workOrderId, token);
            var work = await workOrders.FindAsync(grants, active.UserId, workOrderId, token);
            await RequirePlannerAsync(work, grants, active.UserId, token);
            var row = await HoldReservationAsync(id, token);
            RequireOpen(row);
            await ledger.ReleaseAsync([row], active.UserId, token);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await ReadOneAsync(id, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Hands out parts of a reservation. That is the only way for a part to leave a store for work.</summary>
    public Task<StockChange> IssueAsync(
        ActiveSession active, StockIssue issue, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(issue);
        StockService.CheckReason(issue.Reason);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = IssuingScope(grants);
            var workOrderId = await context.StockReservations.Where(row => row.Id == issue.ReservationId)
                .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(token)
                ?? throw FieldChecks.NotSupported("reservationId");
            await context.LockWorkOrderAsync(workOrderId, token);
            var row = await HoldReservationAsync(issue.ReservationId, token);
            if (!scope.Includes(row.FacilityId) || !await MayHearOfAsync(workOrderId, grants, active.UserId, token))
            {
                throw FieldChecks.NotSupported("reservationId");
            }

            RequireOpen(row);
            var part = await ledger.HoldPartAsync(row.PartId, token);
            part.RequireCode(issue.Code);
            StockRules.RequireQuantity("quantity", issue.Quantity, part.Unit);
            if (issue.Quantity > row.Remaining)
            {
                throw new RejectedException(RejectionKind.Conflict, "stock.not_reserved");
            }

            var places = await ledger.HoldPlacesAsync([row.BinId], token);
            var balance = (await ledger.HoldBalancesAsync(part, [places[row.BinId]], token))[row.BinId];
            row.Remaining -= issue.Quantity;
            balance.Reserved -= issue.Quantity;
            var movement = ledger.Move(
                part, balance, StockMovementKind.Issue, -issue.Quantity,
                new MovementNote(active.UserId, issue.Reason, WorkOrderId: row.WorkOrderId));
            row.ClosedAt = row.Remaining == 0 ? movement.MovedAt : null;
            await context.TakeSerialsAsync(movement, issue.Serials, await context.PartNeeds.AnyAsync(
                need => need.WorkOrderId == workOrderId && need.PartId == part.Id && need.NeedsSerial, token), token);
            await costs.CountIssueAsync(movement, token);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(ScannedParts.SerialInUse, token);
            return await queries.DescribeAsync(grants, active.UserId, balance, movement, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Takes parts back that work did not use. It names the issue, and all returns of one issue together never bring back
    /// more than it took. Closed work can still return something.
    /// </summary>
    public Task<StockChange> ReturnAsync(
        ActiveSession active, StockReturn request, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        StockService.CheckReason(request.Reason);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = IssuingScope(grants);
            var issue = await context.StockMovements.SingleOrDefaultAsync(
                row => row.Id == request.IssueId && row.Kind == StockMovementKind.Issue, token);
            if (issue?.WorkOrderId is not { } workOrderId || !scope.Includes(issue.FacilityId))
            {
                throw FieldChecks.NotSupported("issueId");
            }

            // Every return of this issue holds the same work, so the sum below is complete.
            await context.LockWorkOrderAsync(workOrderId, token);
            if (!await MayHearOfAsync(workOrderId, grants, active.UserId, token))
            {
                throw FieldChecks.NotSupported("issueId");
            }

            var part = await ledger.HoldPartAsync(issue.PartId, token);
            part.RequireCode(request.Code);
            StockRules.RequireQuantity("quantity", request.Quantity, part.Unit);
            var returned = await context.StockMovements.Where(row => row.ReturnsId == issue.Id)
                .SumAsync(row => row.Quantity, token);
            if (returned + request.Quantity > -issue.Quantity)
            {
                throw new RejectedException(RejectionKind.Conflict, "stock.return_too_large");
            }

            var places = await ledger.HoldPlacesAsync([request.BinId], token);
            var place = StockService.PlaceOf(places, request.BinId, new AccessScope([issue.FacilityId]), "binId");
            StockService.RequireOpen(place);
            var balance = (await ledger.HoldBalancesAsync(part, [place], token))[place.BinId];
            var movement = ledger.Move(
                part, balance, StockMovementKind.Return, request.Quantity,
                new MovementNote(active.UserId, request.Reason, ReturnsId: issue.Id, WorkOrderId: workOrderId));
            await context.ReturnSerialsAsync(issue, movement, request.Serials, token);
            await costs.CountReturnAsync(issue, movement, returned, token);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await queries.DescribeAsync(grants, active.UserId, balance, movement, token);
        }, cancellationToken);
    }

    private static string NumberOf(int year, int sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"{year}-{sequence:D5}");

    private static AccessScope IssuingScope(IReadOnlyCollection<AccessGrant> grants) =>
        AccessRules.ScopeOf(grants, Permission.IssueStock) ?? throw Forbidden();

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    private Task<StockReservation> HoldReservationAsync(Guid id, CancellationToken cancellationToken) =>
        context.StockReservations.FromSql(
            $"SELECT * FROM org.stock_reservations WHERE id = {id} FOR UPDATE").SingleAsync(cancellationToken);

    private static void RequireOpen(StockReservation row)
    {
        if (row.ClosedAt is not null)
        {
            throw new RejectedException(RejectionKind.Conflict, "stock.reservation_closed");
        }
    }

    /// <summary>
    /// False for work that <see cref="StockReader.UnhiddenWork"/> leaves out. The answer is then the same as for work that does
    /// not exist.
    /// </summary>
    private Task<bool> MayHearOfAsync(
        Guid workOrderId, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        stock.UnhiddenWork(StockView.Of(grants, userId)).AnyAsync(row => row.Id == workOrderId, cancellationToken);

    /// <summary>Holds work that still goes on, for somebody who plans it or does it.</summary>
    private async Task<WorkOrder> HoldPlannedWorkAsync(
        Guid id, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        await context.LockWorkOrderAsync(id, cancellationToken);
        var work = await workOrders.FindAsync(grants, userId, id, cancellationToken);
        await RequirePlannerAsync(work, grants, userId, cancellationToken);
        return WorkOrderRules.Allows(work.Status, WorkOrderAction.AddFile) ? work : throw WorkOrderRefusals.WrongStatus();
    }

    private async Task RequirePlannerAsync(
        WorkOrder work, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        if (!await MayPlanAsync(work, grants, userId, cancellationToken))
        {
            throw Forbidden();
        }
    }

    private async Task<bool> MayPlanAsync(
        WorkOrder work, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        AccessRules.IsAllowed(grants, Permission.ViewStock, work.FacilityId)
        && (AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId)
            || await workOrders.IsWorkerAsync(work, grants, userId, cancellationToken));

    private async Task<WorkParts> DescribeAsync(
        WorkOrder work, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var id = work.Id;
        var needs = await context.PartNeeds.AsNoTracking().Where(row => row.WorkOrderId == id)
            .ToDictionaryAsync(row => row.PartId, cancellationToken);
        var held = await context.StockReservations.Where(row => row.WorkOrderId == id && row.ClosedAt == null)
            .GroupBy(row => row.PartId).Select(group => new { group.Key, Sum = group.Sum(row => row.Remaining) })
            .ToDictionaryAsync(row => row.Key, row => row.Sum, cancellationToken);
        var used = await context.StockMovements.Where(row => row.WorkOrderId == id)
            .GroupBy(row => row.PartId).Select(group => new { group.Key, Sum = -group.Sum(row => row.Quantity) })
            .ToDictionaryAsync(row => row.Key, row => row.Sum, cancellationToken);
        var ids = needs.Keys.Union(held.Keys).Union(used.Keys).ToArray();
        var seesStock = AccessRules.IsAllowed(grants, Permission.ViewStock, work.FacilityId);
        var seesCosts = AccessRules.IsAllowed(grants, Permission.ViewStockCosts, work.FacilityId);
        var parts = await context.Parts.Where(row => ids.Contains(row.Id)).OrderBy(row => row.Sku)
            .Select(row => new
            {
                row.Id,
                row.Sku,
                row.Name,
                row.Unit,
                row.UnitCost,
                row.Currency,
                Available = context.StockBalances
                    .Where(balance => balance.PartId == row.Id && balance.FacilityId == work.FacilityId)
                    .Sum(balance => balance.OnHand - balance.Reserved),
            }).ToListAsync(cancellationToken);
        return new WorkParts(
            [.. parts.Select(row => new WorkPartItem(
                row.Id, row.Sku, row.Name, row.Unit, needs.GetValueOrDefault(row.Id)?.Quantity ?? 0,
                held.GetValueOrDefault(row.Id), used.GetValueOrDefault(row.Id), seesStock ? row.Available : null,
                seesCosts ? row.UnitCost : null, seesCosts ? row.Currency : null,
                needs.GetValueOrDefault(row.Id)?.Version ?? 0))],
            seesStock
                ? await ReadAsync(
                    context.StockReservations.Where(row => row.WorkOrderId == id && row.ClosedAt == null),
                    StockView.Of(grants, userId), 0, int.MaxValue, cancellationToken)
                : [],
            WorkOrderRules.Allows(work.Status, WorkOrderAction.AddFile)
                && await MayPlanAsync(work, grants, userId, cancellationToken));
    }

    private async Task<ReservationItem> ReadOneAsync(
        Guid id, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        (await ReadAsync(
            context.StockReservations.Where(row => row.Id == id), StockView.Of(grants, userId), 0, 1,
            cancellationToken))[0];

    private async Task<List<ReservationItem>> ReadAsync(
        IQueryable<StockReservation> rows, StockView view, int offset, int size, CancellationToken cancellationToken)
    {
        var known = stock.KnownWork(view);
        var found = await (
            from row in rows
            join part in context.Parts on row.PartId equals part.Id
            join bin in context.Bins on row.BinId equals bin.Id
            join store in context.Warehouses on row.WarehouseId equals store.Id
            orderby row.CreatedAt descending, row.Id descending
            select new
            {
                Reservation = row,
                part.Sku,
                PartName = part.Name,
                part.Unit,
                Bin = bin.Code,
                Store = store.Name,
                Work = known.Where(work => work.Id == row.WorkOrderId)
                    .Select(work => new { work.Year, work.Sequence }).FirstOrDefault(),
                Person = context.MemberProfiles.Where(profile => profile.UserId == row.CreatedBy)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            }).AsNoTracking().Skip(offset).Take(size).ToListAsync(cancellationToken);
        return [.. found.Select(line =>
        {
            var row = line.Reservation;
            return new ReservationItem(
                row.Id, line.Work is null ? null : row.WorkOrderId,
                line.Work is { } work ? NumberOf(work.Year, work.Sequence) : null,
                row.PartId, line.Sku, line.PartName, line.Unit, row.BinId, line.Bin, row.WarehouseId, line.Store,
                row.FacilityId, row.Quantity, row.Remaining, line.Person, row.CreatedAt, row.ClosedAt);
        })];
    }
}
