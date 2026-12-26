using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Findings;

/// <summary>Reminds of corrections that are owed, and tells others when they are late. Several workers can run it at once.</summary>
public sealed partial class FindingSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<FindingSweep> logger)
{
    /// <returns>The number of notices that this run has handled.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, TellAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.Findings.IgnoreQueryFilters()
            .Where(row => row.NextNoticeAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.NextNoticeAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> TellAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var notifier = services.GetRequiredService<FindingNotifier>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.Findings.FromSql(
                    $"SELECT * FROM org.findings WHERE id = {due.Id} AND next_notice_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                // The version stays, so a form that somebody has open can still be saved.
                await notifier.SendNextAsync(row, now, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Notice of finding {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
