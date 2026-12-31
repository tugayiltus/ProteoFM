using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.LocationSharing;

/// <summary>
/// Saves the end of sessions that are over, and deletes positions and sessions whose time has passed. No refusal waits for
/// it: a session counts as over from the first moment on. Several workers can run it at once, and as often as they want.
/// </summary>
public sealed partial class SharingSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<SharingSweep> logger)
{
    /// <returns>The number of organizations in which this run has changed something.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, CleanAsync,
        (due, error) => LogFailure(logger, due.TenantId, error.GetType().Name, error.StackTrace), cancellationToken);

    /// <summary>The organizations in which somebody shares now, or in which something has to go.</summary>
    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.SharingSessions.IgnoreQueryFilters()
            .Where(row => row.EndedAt == null || row.KeepUntil <= now).Select(row => row.TenantId)
            .Union(context.SharingPoints.IgnoreQueryFilters().Where(row => row.KeepUntil <= now)
                .Select(row => row.TenantId))
            .Where(tenant => !passed.Contains(tenant)).OrderBy(tenant => tenant).Take(DueRecords.BatchSize)
            .Select(tenant => new DueRecord(tenant, tenant)).ToListAsync(cancellationToken);
    }

    /// <returns>False when nothing had to change. Most sessions simply go on.</returns>
    private async Task<bool> CleanAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var facts = services.GetRequiredService<SharingFactReader>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token => await SaveEndsAsync(context, facts, now, token) + await DeleteAsync(context, now, token) > 0,
            cancellationToken);
    }

    private static async Task<int> SaveEndsAsync(
        ProteoDbContext context, SharingFactReader facts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var open = await context.SharingSessions.AsNoTracking().Where(row => row.EndedAt == null).OrderBy(row => row.Id)
            .ToListAsync(cancellationToken);
        var changed = 0;
        foreach (var (id, end) in await facts.FindEndsAsync(open, now, cancellationToken))
        {
            var keepUntil = end.At + SharingService.SessionLifetime;

            // The person may have stopped it in the meantime. The first end stays.
            changed += await context.SharingSessions.Where(row => row.Id == id && row.EndedAt == null)
                .ExecuteUpdateAsync(
                    row => row.SetProperty(item => item.EndedAt, end.At).SetProperty(item => item.EndReason, end.Reason)
                        .SetProperty(item => item.KeepUntil, keepUntil),
                    cancellationToken);
        }

        return changed;
    }

    private static async Task<int> DeleteAsync(
        ProteoDbContext context, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var over = context.SharingSessions.Where(row => row.KeepUntil <= now);
        return await context.SharingPoints
                .Where(row => row.KeepUntil <= now || over.Any(session => session.Id == row.SessionId))
                .ExecuteDeleteAsync(cancellationToken)
            + await context.SharingLooks.Where(row => over.Any(session => session.Id == row.SessionId))
                .ExecuteDeleteAsync(cancellationToken)
            + await over.ExecuteDeleteAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The shared positions of organization {TenantId} could not be cleaned up: {ErrorType}\n{Trace}")]
    private static partial void LogFailure(ILogger logger, Guid tenantId, string errorType, string? trace);
}
