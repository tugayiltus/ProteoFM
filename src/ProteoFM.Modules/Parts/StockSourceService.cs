using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Parts;

/// <summary>
/// Names the one system that keeps the stock of a store or of a part, and takes its lists over. It connects to nothing: a
/// person or a client of the API brings the list.
/// </summary>
public sealed class StockSourceService(
    ProteoDbContext context, OrganizationAccess access, StockReader stock, StockLedger ledger,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const int MostBins = 1000;
    private const string SourceExists = "stock.source_exists";

    public Task<Page<StockSourceItem>> ListAsync(
        ActiveSession active, Guid? warehouseId, Guid? partId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return stock.ReadAsync(active, async (view, token) =>
        {
            var sites = view.Stock.FacilityIds;
            var rows = context.StockSources.Where(row =>
                (row.FacilityId == null || sites == null || sites.Contains(row.FacilityId.Value))
                && (warehouseId == null || row.WarehouseId == warehouseId) && (partId == null || row.PartId == partId));
            return new Page<StockSourceItem>(
                await Describe(rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size))
                    .ToListAsync(token),
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<StockSourceItem> CreateAsync(
        ActiveSession active, NewStockSource source, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(source);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", source.Name, Lengths.Name);
        if (source.WarehouseId is null == source.PartId is null)
        {
            errors["warehouseId"] = [source.PartId is null ? "required" : "not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManageParts, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var facilityId = await HoldAsync(scope, source.WarehouseId, source.PartId, token)
                ?? throw FieldChecks.NotSupported(source.PartId is null ? "warehouseId" : "partId");
            var row = new StockSource
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = facilityId.FacilityId,
                WarehouseId = source.WarehouseId,
                PartId = source.PartId,
                Name = source.Name.Trim(),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("stock_source.added", StockSource.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync(SourceExists, token);
            return await FindAsync(row.Id, token);
        }, cancellationToken);
    }

    /// <summary>From then on ProteoFM keeps the quantities, starting with those of the last list.</summary>
    public Task DeleteAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageParts, async (scope, token) =>
        {
            var row = await LockAsync(id, token);
            _ = await HoldAsync(scope, row.WarehouseId, row.PartId, token) ?? throw StockReader.NotFound();
            context.Remove(row);
            events.Audit("stock_source.removed", StockSource.Subject, id, active.UserId);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Sets the bins to what the other system says, each difference as one line of the ledger. All of the list is taken over
    /// or nothing.
    /// </summary>
    public Task<StockReconciliationResult> ReconcileAsync(
        ActiveSession active, Guid id, StockReconciliation list, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(list);
        Check(list);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = AccessRules.ScopeOf(await context.HoldGrantsAsync(active, token), Permission.CountStock)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");

            // The source comes before the parts and the stores, also when somebody removes it.
            var source = await LockAsync(id, token);
            if (source.FacilityId is { } site && !scope.Includes(site))
            {
                throw StockReader.NotFound();
            }

            if (!string.Equals(source.Name, list.Source.Trim(), StringComparison.Ordinal))
            {
                throw StockSources.KeptElsewhere();
            }

            if (source.Version != list.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            var changed = await BookAsync(source, list.Bins, scope, active.UserId, token);
            source.LastReconciledAt = clock.GetUtcNow();
            source.Version++;
            events.Audit(
                "stock_source.reconciled", StockSource.Subject, id, active.UserId, new { bins = list.Bins.Count, changed });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return new StockReconciliationResult(await FindAsync(id, token), changed);
        }, cancellationToken);
    }

    private async Task<int> BookAsync(
        StockSource source, IReadOnlyList<ReconciledBin> bins, AccessScope scope, Guid userId,
        CancellationToken cancellationToken)
    {
        var lines = bins.Select((bin, index) => (Bin: bin, Index: index)).GroupBy(line => line.Bin.PartId)
            .OrderBy(group => group.Key).ToList();
        var parts = new Dictionary<Guid, Part>();
        foreach (var group in lines)
        {
            // An unknown part and one of another source are refused at their line.
            if ((source.PartId is { } only && only != group.Key)
                || !await context.Parts.AnyAsync(row => row.Id == group.Key, cancellationToken))
            {
                throw FieldChecks.NotSupported($"bins[{group.First().Index}].partId");
            }

            var part = await ledger.HoldPartAsync(group.Key, cancellationToken);
            parts.Add(part.Id, part);
            foreach (var (bin, index) in group)
            {
                StockRules.RequireQuantity($"bins[{index}].quantity", bin.Quantity, part.Unit, mayBeZero: true);
            }
        }

        var places = await ledger.HoldPlacesAsync([.. bins.Select(bin => bin.BinId).Distinct()], cancellationToken);
        for (var index = 0; index < bins.Count; index++)
        {
            var place = StockService.PlaceOf(places, bins[index].BinId, scope, $"bins[{index}].binId");
            if (source.WarehouseId is { } store && store != place.WarehouseId)
            {
                throw FieldChecks.NotSupported($"bins[{index}].binId");
            }
        }

        var changed = 0;
        foreach (var group in lines)
        {
            var part = parts[group.Key];
            var balances = await ledger.HoldImportedAsync(
                source, part, [.. group.Select(line => places[line.Bin.BinId])], cancellationToken);
            foreach (var (bin, _) in group)
            {
                var balance = balances[bin.BinId];
                var difference = bin.Quantity - balance.OnHand;
                if (difference == 0)
                {
                    continue;
                }

                if (difference > 0)
                {
                    StockService.RequireOpen(places[bin.BinId]);
                }

                if (bin.Quantity < balance.Reserved)
                {
                    throw new RejectedException(RejectionKind.Conflict, "stock.below_reserved");
                }

                ledger.Move(part, balance, StockMovementKind.Count, difference, new MovementNote(userId, source.Name));
                changed++;
            }
        }

        return changed;
    }

    /// <summary>
    /// Holds the store or the part, so that no quantity changes at the same moment. Null when the person may not decide about
    /// it.
    /// </summary>
    private async Task<Held?> HoldAsync(
        AccessScope scope, Guid? warehouseId, Guid? partId, CancellationToken cancellationToken)
    {
        if (partId is not null)
        {
            // A part lies at all sites, so only somebody with the right for all of them names its source.
            return scope.IsWholeOrganization
                && await context.Parts.FromSql($"SELECT * FROM org.parts WHERE id = {partId} FOR UPDATE").AsNoTracking()
                    .SingleOrDefaultAsync(cancellationToken) is not null
                ? new Held(FacilityId: null)
                : null;
        }

        var store = await context.Warehouses.FromSql($"SELECT * FROM org.warehouses WHERE id = {warehouseId} FOR UPDATE")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return store is not null && scope.Includes(store.FacilityId) ? new Held(store.FacilityId) : null;
    }

    private async Task<StockSource> LockAsync(Guid id, CancellationToken cancellationToken) =>
        await context.StockSources.FromSql($"SELECT * FROM org.stock_sources WHERE id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken) ?? throw StockReader.NotFound();

    private Task<StockSourceItem> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Describe(context.StockSources.Where(row => row.Id == id)).SingleAsync(cancellationToken);

    private IQueryable<StockSourceItem> Describe(IQueryable<StockSource> rows) => rows.Select(row => new StockSourceItem(
        row.Id,
        context.Warehouses.Where(store => store.Id == row.WarehouseId)
            .Select(store => new NamedReference(store.Id, store.Name)).FirstOrDefault(),
        context.Parts.Where(part => part.Id == row.PartId).Select(part => new NamedReference(part.Id, part.Name))
            .FirstOrDefault(),
        row.FacilityId, row.Name, row.LastReconciledAt, row.Version));

    private static void Check(StockReconciliation list)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("source", list.Source, Lengths.Name);
        if (list.Bins is null or { Count: 0 })
        {
            errors["bins"] = ["required"];
        }
        else if (list.Bins.Count > MostBins || list.Bins.DistinctBy(bin => (bin.PartId, bin.BinId)).Count() < list.Bins.Count)
        {
            errors["bins"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <param name="FacilityId">The site of a store. Null for a part.</param>
    private sealed record Held(Guid? FacilityId);
}
