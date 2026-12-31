using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <summary>Tries messages to outside systems again when their wait is over. Several workers can run it at once.</summary>
public sealed partial class IntegrationSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<IntegrationSweep> logger)
{
    /// <returns>The number of messages that this run has handled.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        DueRecords.HandleAsync(FindFailedAsync, RepeatAsync, Log, cancellationToken);

    private void Log(DueRecord due, Exception error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);

    private async Task<List<DueRecord>> FindFailedAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.Deliveries.IgnoreQueryFilters()
            .Where(row => row.NextTryAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.NextTryAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> RepeatAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var events = scope.ServiceProvider.GetRequiredService<EventRecorder>();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.Deliveries.FromSql(
                    $"SELECT * FROM org.deliveries WHERE id = {due.Id} AND next_try_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                WebhookWriter.Repeat(events, row);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Message {Id} to an outside system could not be planned again: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
