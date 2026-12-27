using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkPermits;

/// <summary>Ends the permits whose period is over, and lets the work rest that ran under them.</summary>
public sealed partial class PermitSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PermitSweep> logger)
{
    /// <returns>The number of permits that this run has ended.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, EndAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.WorkPermits.IgnoreQueryFilters()
            .Where(row => (row.State == WorkPermitState.Approved || row.State == WorkPermitState.Active)
                && row.ValidUntil <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.ValidUntil).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> EndAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                // A person locks the work first and then changes the permit, so the worker keeps the same order.
                var works = await context.WorkOrders.FromSql(
                    $"""
                    SELECT * FROM org.work_orders WHERE id = (SELECT work_order_id FROM org.work_permits WHERE id = {due.Id})
                    FOR UPDATE SKIP LOCKED
                    """).ToListAsync(token);
                if (works is not [var work])
                {
                    return false;
                }

                var permit = await context.WorkPermits.SingleAsync(row => row.Id == due.Id, token);
                if (permit.State is not (WorkPermitState.Approved or WorkPermitState.Active)
                    || permit.ValidUntil > clock.GetUtcNow())
                {
                    return false;
                }

                var gate = services.GetRequiredService<PermitGate>();
                permit.State = WorkPermitState.Expired;
                permit.StoppedAt = permit.ValidUntil;
                permit.Version++;
                services.GetRequiredService<EventRecorder>()
                    .Audit("work_permit.expired", WorkPermit.Subject, permit.Id, actorUserId: null);
                await context.SaveChangesAsync(token);
                await gate.HoldAndCountAsync(work, permit.ValidUntil, userId: null, token);
                await gate.TellEndAsync(permit, work, userId: null, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The end of permit {Id} could not be stored: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
