using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Purchasing;

/// <param name="WarehouseId">The store that is to receive it. The purchaser can choose another one.</param>
/// <param name="WorkOrderId">The work that lacks the part. Its category names the queue.</param>
/// <param name="CategoryId">Names the queue when there is no work.</param>
/// <param name="VendorId">A proposal. Without one, the vendor of the best offer is proposed.</param>
public sealed record NewPurchaseRequest(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] Guid PartId,
    [property: JsonRequired] decimal Quantity, Guid? WarehouseId = null, Guid? WorkOrderId = null, Guid? CategoryId = null,
    Guid? VendorId = null, DateOnly? NeededOn = null, string? Note = null);

public sealed record PurchaseRequestCancellation(
    [property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <param name="WorkOrderNumber">Null for work that the person does not see.</param>
public sealed record PurchaseRequestItem(
    Guid Id, Guid FacilityId, NamedReference? Queue, Guid PartId, string Sku, string PartName, PartUnit Unit, decimal Quantity,
    Guid? WarehouseId, Guid? WorkOrderId, string? WorkOrderNumber, bool IsFromStock, NamedReference? Vendor,
    DateOnly? NeededOn, string? Note, PurchaseRequestState State, Guid? OrderId, string? RequestedBy,
    DateTimeOffset CreatedAt, string? CancelReason, bool MayCancel, int Version);

public sealed record PurchaseRequestFilter(
    PurchaseRequestState? State = null, Guid? FacilityId = null, Guid? QueueId = null, Guid? PartId = null,
    Guid? WorkOrderId = null);

/// <summary>What work needs of a part and what is still to be bought for it.</summary>
/// <param name="Needed">With the spare quantity.</param>
/// <param name="Covered">What the work holds or used, and what is free in the stores of the site.</param>
/// <param name="Requested">What requests and orders for this work are still to bring.</param>
/// <param name="Missing">What nobody has asked for yet.</param>
public sealed record PurchaseNeed(
    Guid PartId, string Sku, string PartName, PartUnit Unit, decimal Needed, decimal Covered, decimal Requested,
    decimal Missing, NamedReference? ProposedVendor);

/// <summary>Asks for parts to be bought. A request buys nothing and promises nothing (ADR-0067).</summary>
public sealed class PurchaseRequestService(
    ProteoDbContext context, PurchaseGate gate, WorkOrderReader workOrders, StockReader stock, StockLedger ledger,
    EventRecorder events, TimeProvider clock)
{
    public Task<Page<PurchaseRequestItem>> ListAsync(
        ActiveSession active, PurchaseRequestFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return gate.ReadAsync(active, async (view, token) =>
        {
            // Looking for the requests of hidden work must not tell that it exists.
            var known = Known(view);
            var rows = context.RequestsFor(view).Where(row =>
                (filter.State == null || row.State == filter.State)
                && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && (filter.QueueId == null || row.QueueId == filter.QueueId)
                && (filter.PartId == null || row.PartId == filter.PartId)
                && (filter.WorkOrderId == null
                    || (row.WorkOrderId == filter.WorkOrderId && known.Any(work => work.Id == row.WorkOrderId))));
            return new Page<PurchaseRequestItem>(
                await ReadAsync(rows, view, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>What the work still lacks, with a vendor to buy it from.</summary>
    public Task<IReadOnlyList<PurchaseNeed>> ReadNeedsAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken) =>
        gate.ReadAsync<IReadOnlyList<PurchaseNeed>>(active, async (view, token) =>
        {
            var work = await workOrders.FindAsync(view.Grants, view.UserId, workOrderId, token);
            if (!view.Has(Permission.RequestPurchases, work.FacilityId))
            {
                throw PurchaseRefusals.Forbidden();
            }

            var today = await context.TodayAsync(clock, token);
            var needs = new List<PurchaseNeed>();
            foreach (var need in await FindNeedsAsync(work, partId: null, token))
            {
                needs.Add(need.Missing == 0 ? need : need with
                {
                    ProposedVendor = await context.ProposeVendorAsync(
                        work.FacilityId, need.PartId, need.Missing, today, token),
                });
            }

            return needs;
        }, cancellationToken);

    public Task<PurchaseRequestItem> CreateAsync(
        ActiveSession active, NewPurchaseRequest request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", request.Note, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        return gate.WriteAsync<PurchaseRequestItem>(active, key, async (view, token) =>
        {
            if (!view.Has(Permission.RequestPurchases, request.FacilityId))
            {
                throw PurchaseRefusals.Forbidden();
            }

            // Whoever holds the work asks alone, so two requests at the same moment do not buy the same shortage twice.
            var work = request.WorkOrderId is { } workOrderId ? await HoldWorkAsync(view, request, workOrderId, token) : null;
            var part = await ledger.HoldPartAsync(request.PartId, token);
            StockService.RequireActive(part);
            StockRules.RequireQuantity("quantity", request.Quantity, part.Unit);
            await CheckPlacesAsync(request, token);
            if (work is not null)
            {
                var need = (await FindNeedsAsync(work, part.Id, token)).SingleOrDefault()
                    ?? throw FieldChecks.NotSupported("partId");
                if (request.Quantity > need.Missing)
                {
                    throw PurchaseRefusals.AlreadyRequested();
                }
            }

            var today = await context.TodayAsync(clock, token);
            var row = new PurchaseRequest
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                QueueId = await context.QueueForAsync(
                    request.FacilityId, work is null ? request.CategoryId : work.CategoryId, token),
                PartId = part.Id,
                Quantity = request.Quantity,
                WarehouseId = request.WarehouseId,
                WorkOrderId = work?.Id,
                VendorId = request.VendorId ?? (await context.ProposeVendorAsync(
                    request.FacilityId, part.Id, request.Quantity, today, token))?.Id,
                NeededOn = request.NeededOn,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("purchase_request.added", PurchaseRequest.Subject, row.Id, active.UserId);
            return new($"{collection}/{row.Id}", token => ReadOneAsync(row.Id, view, token));
        }, cancellationToken);
    }

    /// <summary>Takes back what no order has taken. The person who asked and the purchasers can do it.</summary>
    public Task<PurchaseRequestItem> CancelAsync(
        ActiveSession active, Guid id, PurchaseRequestCancellation cancellation, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(cancellation);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", cancellation.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return gate.WriteAsync<PurchaseRequestItem>(active, key, async (view, token) =>
        {
            var row = await context.PurchaseRequests
                .FromSql($"SELECT * FROM org.purchase_requests WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(token);
            if (row is null || !await context.RequestsFor(view).AnyAsync(other => other.Id == id, token))
            {
                throw PurchaseRefusals.NotFound();
            }

            if (row.CreatedBy != active.UserId && !view.Has(Permission.ManagePurchases, row.FacilityId))
            {
                throw PurchaseRefusals.Forbidden();
            }

            PurchaseRefusals.RequireVersion(row.Version, cancellation.Version);
            if (row.State != PurchaseRequestState.Open)
            {
                throw PurchaseRefusals.WrongStatus();
            }

            row.State = PurchaseRequestState.Cancelled;
            row.CancelReason = cancellation.Reason.Trim();
            row.Version++;
            if (row.WarehouseId is { } store)
            {
                await ledger.AskForCheckAsync([row.PartId], store, token);
            }

            events.Audit("purchase_request.cancelled", PurchaseRequest.Subject, id, active.UserId);
            return new(location, token => ReadOneAsync(id, view, token));
        }, cancellationToken);
    }

    private async Task<WorkOrder> HoldWorkAsync(
        PurchaseView view, NewPurchaseRequest request, Guid workOrderId, CancellationToken cancellationToken)
    {
        await context.LockWorkOrderAsync(workOrderId, cancellationToken);
        var work = await workOrders.FindAsync(view.Grants, view.UserId, workOrderId, cancellationToken);
        if (work.FacilityId != request.FacilityId)
        {
            throw FieldChecks.NotSupported("workOrderId");
        }

        return WorkOrderRules.Allows(work.Status, WorkOrderAction.AddFile) ? work : throw WorkOrderRefusals.WrongStatus();
    }

    private async Task CheckPlacesAsync(NewPurchaseRequest request, CancellationToken cancellationToken)
    {
        if (request.WarehouseId is { } store && !await context.Warehouses.AnyAsync(
            row => row.Id == store && row.FacilityId == request.FacilityId && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("warehouseId");
        }

        if (request.CategoryId is { } category
            && !await context.RequestCategories.AnyAsync(row => row.Id == category, cancellationToken))
        {
            throw FieldChecks.NotSupported("categoryId");
        }

        if (request.VendorId is { } vendor && !await context.VendorsIn(new AccessScope([request.FacilityId]))
            .AnyAsync(row => row.Id == vendor && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("vendorId");
        }
    }

    private async Task<List<PurchaseNeed>> FindNeedsAsync(
        WorkOrder work, Guid? partId, CancellationToken cancellationToken)
    {
        var rows = await context.PartNeeds
            .Where(need => need.WorkOrderId == work.Id && (partId == null || need.PartId == partId))
            .Join(context.Parts, need => need.PartId, part => part.Id, (need, part) => new { need, part })
            .OrderBy(row => row.part.Sku)
            .Select(row => new
            {
                row.part.Id,
                row.part.Sku,
                row.part.Name,
                row.part.Unit,
                row.need.Quantity,
                row.need.SpareQuantity,
                Held = context.StockReservations
                    .Where(line => line.WorkOrderId == work.Id && line.PartId == row.part.Id && line.ClosedAt == null)
                    .Sum(line => line.Remaining),
                Used = -context.StockMovements
                    .Where(line => line.WorkOrderId == work.Id && line.PartId == row.part.Id).Sum(line => line.Quantity),
                Free = context.StockBalances
                    .Where(line => line.PartId == row.part.Id && line.FacilityId == work.FacilityId)
                    .Sum(line => line.OnHand - line.Reserved),
                Open = context.PurchaseRequests
                    .Where(line => line.WorkOrderId == work.Id && line.PartId == row.part.Id
                        && line.State == PurchaseRequestState.Open)
                    .Sum(line => line.Quantity),
            }).ToListAsync(cancellationToken);
        var needs = new List<PurchaseNeed>();
        foreach (var row in rows)
        {
            var requested = row.Open + await OrderedAsync(work.Id, row.Id, cancellationToken);
            var covered = row.Held + row.Used + row.Free;
            var wanted = PartSupply.Wanted(row.Quantity, row.SpareQuantity);
            needs.Add(new PurchaseNeed(
                row.Id, row.Sku, row.Name, row.Unit, wanted, covered, requested,
                Math.Max(0, wanted - covered - requested), ProposedVendor: null));
        }

        return needs;
    }

    /// <summary>What orders are still to bring for the requests of this work.</summary>
    private async Task<decimal> OrderedAsync(Guid workOrderId, Guid partId, CancellationToken cancellationToken)
    {
        var lines = await context.CurrentLines().Where(line => line.PartId == partId
            && context.PurchaseRequests.Any(request => request.Id == line.RequestId && request.WorkOrderId == workOrderId
                && request.State == PurchaseRequestState.Ordered && request.OrderId == line.OrderId)
            && context.PurchaseOrders.Any(
                order => order.Id == line.OrderId && order.State != PurchaseOrderState.Closed))
            .Select(line => new { line.Id, line.Quantity }).ToListAsync(cancellationToken);
        var received = await context.ReceivedAsync([.. lines.Select(line => line.Id)], cancellationToken);
        return lines.Sum(line => line.Quantity - received.GetValueOrDefault(line.Id));
    }

    private IQueryable<WorkOrder> Known(PurchaseView view) => stock.KnownWork(StockView.Of(view.Grants, view.UserId));

    private async Task<PurchaseRequestItem> ReadOneAsync(Guid id, PurchaseView view, CancellationToken cancellationToken) =>
        (await ReadAsync(
            context.PurchaseRequests.Where(row => row.Id == id), view, 0, 1, cancellationToken))[0];

    private async Task<List<PurchaseRequestItem>> ReadAsync(
        IQueryable<PurchaseRequest> rows, PurchaseView view, int offset, int size, CancellationToken cancellationToken)
    {
        var known = Known(view);

        // What was written about hidden work would tell of it. Its request stays, because somebody has to buy the part.
        var unhidden = stock.UnhiddenWork(StockView.Of(view.Grants, view.UserId));
        var found = await (
            from row in rows
            join part in context.Parts on row.PartId equals part.Id
            orderby row.CreatedAt descending, row.Id descending
            select new
            {
                Request = row,
                part.Sku,
                PartName = part.Name,
                part.Unit,
                Queue = context.PurchaseQueues.Where(queue => queue.Id == row.QueueId).Select(queue => queue.Name)
                    .FirstOrDefault(),
                Vendor = context.Vendors.Where(vendor => vendor.Id == row.VendorId).Select(vendor => vendor.Name)
                    .FirstOrDefault(),
                Work = known.Where(work => work.Id == row.WorkOrderId)
                    .Select(work => new { work.Year, work.Sequence }).FirstOrDefault(),
                TellsWords = row.WorkOrderId == null || unhidden.Any(work => work.Id == row.WorkOrderId),
                Person = context.MemberProfiles.Where(profile => profile.UserId == row.CreatedBy)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            }).AsNoTracking().Skip(offset).Take(size).ToListAsync(cancellationToken);
        return
        [
            .. found.Select(line =>
            {
                var row = line.Request;
                return new PurchaseRequestItem(
                    row.Id, row.FacilityId, Named(row.QueueId, line.Queue), row.PartId, line.Sku, line.PartName, line.Unit,
                    row.Quantity, row.WarehouseId, line.Work is null ? null : row.WorkOrderId,
                    line.Work is { } work
                        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{work.Year}-{work.Sequence:D5}")
                        : null,
                    row.StockProposalId is not null, Named(row.VendorId, line.Vendor), row.NeededOn,
                    line.TellsWords ? row.Note : null, row.State,
                    row.OrderId, line.Person, row.CreatedAt,
                    line.TellsWords ? row.CancelReason : null,
                    row.State == PurchaseRequestState.Open && (row.CreatedBy == view.UserId
                        || view.Has(Permission.ManagePurchases, row.FacilityId)), row.Version);
            }),
        ];
    }

    private static NamedReference? Named(Guid? id, string? name) =>
        id is { } known && name is not null ? new NamedReference(known, name) : null;
}
