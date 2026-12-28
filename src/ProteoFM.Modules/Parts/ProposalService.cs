using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Parts;

/// <summary>A proposed order, with the numbers that led to it.</summary>
/// <param name="OnHand">What was in the store when it was proposed. The same holds for the next two.</param>
/// <param name="Target">What the order fills up to.</param>
/// <param name="DecidedBy">Null for somebody whose personal data was cleared.</param>
/// <param name="MayDecide">Whether the person who reads it can accept or dismiss it now.</param>
public sealed record ProposalItem(
    Guid Id, ProposalState State, Guid PartId, string Sku, string PartName, PartUnit Unit, Guid WarehouseId,
    string WarehouseName, Guid FacilityId, decimal Quantity, decimal OnHand, decimal Reserved, decimal OpenOrders,
    decimal Target, DateTimeOffset CreatedAt, string? DecidedBy, DateTimeOffset? DecidedAt, string? Reason,
    bool MayDecide, int Version);

public sealed record ProposalFilter(
    ProposalState? State = null, Guid? PartId = null, Guid? FacilityId = null, Guid? WarehouseId = null);

public sealed record ProposalAcceptance([property: JsonRequired] int Version);

public sealed record ProposalDismissal(
    [property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <summary>Shows the proposed orders. Whoever receives goods at the facility decides about them, once.</summary>
public sealed class ProposalService(
    ProteoDbContext context, OrganizationAccess access, StockReader stock, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    /// <summary>The latest first.</summary>
    public Task<Page<ProposalItem>> ListAsync(
        ActiveSession active, ProposalFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var rows = Visible(view).Where(row =>
                (filter.State == null || row.State == filter.State)
                && (filter.PartId == null || row.PartId == filter.PartId)
                && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && (filter.WarehouseId == null || row.WarehouseId == filter.WarehouseId));
            return new Page<ProposalItem>(
                await ReadAsync(rows, view, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ProposalItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        stock.ReadAsync(active, (view, token) => ReadOneAsync(id, view, token), cancellationToken);

    /// <summary>Asks the purchasers to buy it. Nothing is sent to a supplier.</summary>
    public Task<ProposalItem> AcceptAsync(
        ActiveSession active, Guid id, ProposalAcceptance decision, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return DecideAsync(active, id, decision.Version, ProposalState.Accepted, null, key, location, cancellationToken);
    }

    /// <summary>Turns it down for a reason. The next change of the stock can lead to a new proposal.</summary>
    public Task<ProposalItem> DismissAsync(
        ActiveSession active, Guid id, ProposalDismissal decision, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", decision.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return DecideAsync(
            active, id, decision.Version, ProposalState.Dismissed, decision.Reason.Trim(), key, location,
            cancellationToken);
    }

    private Task<ProposalItem> DecideAsync(
        ActiveSession active, Guid id, int version, ProposalState state, string? reason, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var view = StockView.Of(await context.HoldGrantsAsync(active, token), active.UserId);
            var facility = await Visible(view).Where(row => row.Id == id).Select(row => (Guid?)row.FacilityId)
                .SingleOrDefaultAsync(token) ?? throw StockReader.NotFound();
            if (!AccessRules.IsAllowed(view.Grants, Permission.ReceiveStock, facility))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            // The database hands out only an open proposal for a change.
            var row = await context.StockProposals.FromSql(
                $"SELECT * FROM org.stock_proposals WHERE id = {id} AND state = 'Open' FOR UPDATE").SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.Conflict, "stock.proposal_decided");
            if (row.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            row.State = state;
            row.Reason = reason;
            row.DecidedBy = active.UserId;
            row.DecidedAt = clock.GetUtcNow();
            row.Version++;
            if (state == ProposalState.Accepted)
            {
                await RequestPurchaseAsync(row, active.UserId, token);
            }

            events.Audit(
                state == ProposalState.Accepted ? "stock.proposal_accepted" : "stock.proposal_dismissed",
                StockProposal.Subject, id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await ReadOneAsync(id, view, token);
        }, cancellationToken);
    }

    /// <summary>
    /// The purchasers get a request with the numbers of the proposal. It counts as on its way, so the store proposes the
    /// same shortage no second time.
    /// </summary>
    private async Task RequestPurchaseAsync(StockProposal row, Guid userId, CancellationToken cancellationToken)
    {
        var request = new PurchaseRequest
        {
            Id = Guid.CreateVersion7(),
            TenantId = row.TenantId,
            FacilityId = row.FacilityId,
            QueueId = await context.QueueForAsync(row.FacilityId, categoryId: null, cancellationToken),
            PartId = row.PartId,
            Quantity = row.Quantity,
            WarehouseId = row.WarehouseId,
            StockProposalId = row.Id,
            VendorId = (await context.ProposeVendorAsync(
                row.FacilityId, row.PartId, row.Quantity, await context.TodayAsync(clock, cancellationToken),
                cancellationToken))?.Id,
            CreatedBy = userId,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(request);
        events.Audit("purchase_request.added", PurchaseRequest.Subject, request.Id, userId);
    }

    private IQueryable<StockProposal> Visible(StockView view)
    {
        var facilities = view.Stock.FacilityIds;
        return context.StockProposals.Where(row => facilities == null || facilities.Contains(row.FacilityId));
    }

    private async Task<ProposalItem> ReadOneAsync(Guid id, StockView view, CancellationToken cancellationToken) =>
        (await ReadAsync(Visible(view).Where(row => row.Id == id), view, 0, 1, cancellationToken)) is [var found]
            ? found
            : throw StockReader.NotFound();

    private async Task<List<ProposalItem>> ReadAsync(
        IQueryable<StockProposal> rows, StockView view, int offset, int size, CancellationToken cancellationToken)
    {
        var found = await (
            from row in rows
            join part in context.Parts on row.PartId equals part.Id
            join store in context.Warehouses on row.WarehouseId equals store.Id
            orderby row.CreatedAt descending, row.Id descending
            select new
            {
                Proposal = row,
                part.Sku,
                PartName = part.Name,
                part.Unit,
                Store = store.Name,
                Person = context.MemberProfiles.Where(profile => profile.UserId == row.DecidedBy)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            }).AsNoTracking().Skip(offset).Take(size).ToListAsync(cancellationToken);
        return [.. found.Select(line =>
        {
            var row = line.Proposal;
            return new ProposalItem(
                row.Id, row.State, row.PartId, line.Sku, line.PartName, line.Unit, row.WarehouseId, line.Store,
                row.FacilityId, row.Quantity, row.OnHand, row.Reserved, row.OpenOrders, row.Target, row.CreatedAt,
                line.Person, row.DecidedAt, row.Reason,
                row.State == ProposalState.Open
                    && AccessRules.IsAllowed(view.Grants, Permission.ReceiveStock, row.FacilityId),
                row.Version);
        })];
    }
}
