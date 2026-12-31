using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// Tries messages and lines for a ledger again when their wait is over, and deletes readings of datasets that are over. Several
/// workers can run it at once.
/// </summary>
public sealed partial class IntegrationSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<IntegrationSweep> logger)
{
    /// <returns>The number of messages, lines and readings that this run has handled.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken) =>
        await DueRecords.HandleAsync(FindFailedAsync, RepeatAsync, Log, cancellationToken)
        + await DueRecords.HandleAsync(FindUnansweredAsync, RepeatLineAsync, Log, cancellationToken)
        + await DueRecords.HandleAsync(FindOverAsync, DeleteAsync, Log, cancellationToken);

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

    private async Task<List<DueRecord>> FindUnansweredAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.LedgerLines.IgnoreQueryFilters()
            .Where(row => row.NextTryAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.NextTryAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> RepeatLineAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var events = scope.ServiceProvider.GetRequiredService<EventRecorder>();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.LedgerLines.FromSql(
                    $"SELECT * FROM org.ledger_lines WHERE id = {due.Id} AND next_try_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                LedgerDelivery.Repeat(events, row);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    private async Task<List<DueRecord>> FindOverAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.DatasetSnapshots.IgnoreQueryFilters()
            .Where(row => row.ExpiresAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.ExpiresAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    private async Task<bool> DeleteAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token => await context.DatasetSnapshots.Where(row => row.Id == due.Id).ExecuteDeleteAsync(token) > 0,
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Record {Id} of an integration could not be handled: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
