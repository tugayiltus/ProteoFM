using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Parts;

/// <summary>
/// Compares the stores whose stock changed with the reorder points, and proposes one order for each part and store. It only
/// writes a draft and sends no order. Several workers can run it at once.
/// </summary>
public sealed partial class StockSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<StockSweep> logger)
{
    /// <returns>The number of stores that this run has compared.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, CompareAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        return await context.StockBalances.IgnoreQueryFilters()
            .Where(row => row.CheckDueAt != null && !passed.Contains(row.Id))
            .OrderBy(row => row.CheckDueAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker was faster.</returns>
    private async Task<bool> CompareAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                // The proposal refers to the part and the store. Both are held before the balances, as everybody else does.
                // Neither of them ever changes in a balance.
                var place = await context.StockBalances.AsNoTracking().SingleAsync(row => row.Id == due.Id, token);
                var part = await services.GetRequiredService<StockLedger>().HoldPartAsync(place.PartId, token);
                var store = await context.Warehouses.FromSql(
                    $"SELECT * FROM org.warehouses WHERE id = {place.WarehouseId} FOR SHARE").AsNoTracking().SingleAsync(token);

                // All bins of the store are held, so nothing moves while they are added up, and a second worker waits here.
                var bins = await context.StockBalances.FromSql(
                    $"""
                    SELECT * FROM org.stock_balances
                    WHERE part_id = {part.Id} AND warehouse_id = {store.Id}
                    ORDER BY bin_id FOR UPDATE
                    """).ToListAsync(token);
                if (bins.Find(row => row.Id == due.Id) is not { CheckDueAt: not null })
                {
                    return false;
                }

                foreach (var bin in bins)
                {
                    bin.CheckDueAt = null;
                }

                await ProposeAsync(services, part, store, bins, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>While a draft waits for a decision there is no second one, however often the stock is low.</summary>
    private async Task ProposeAsync(
        IServiceProvider services, Part part, Warehouse store, List<StockBalance> bins,
        CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<ProteoDbContext>();
        if (!part.IsActive || !store.IsActive
            || await context.StockProposals.AnyAsync(
                row => row.PartId == part.Id && row.WarehouseId == store.Id && row.State == ProposalState.Open,
                cancellationToken))
        {
            return;
        }

        var onHand = bins.Sum(row => row.OnHand);
        var reserved = bins.Sum(row => row.Reserved);
        var ordered = await services.GetRequiredService<IOpenOrders>()
            .QuantityAsync(part.Id, store.Id, cancellationToken);
        if (StockRules.ProposedQuantity(onHand - reserved + ordered, part.ReorderPoint, part.MaximumStock) is not { } quantity)
        {
            return;
        }

        var proposal = new StockProposal
        {
            Id = Guid.CreateVersion7(),
            TenantId = store.TenantId,
            PartId = part.Id,
            WarehouseId = store.Id,
            FacilityId = store.FacilityId,
            Quantity = quantity,
            OnHand = onHand,
            Reserved = reserved,
            OpenOrders = ordered,
            Target = part.MaximumStock!.Value,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(proposal);
        services.GetRequiredService<EventRecorder>().Audit("stock.proposed", StockProposal.Subject, proposal.Id, null);
        await services.GetRequiredService<Notifier>().NotifyAboutProposalAsync(proposal, cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Stock of bin {Id} could not be compared: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
