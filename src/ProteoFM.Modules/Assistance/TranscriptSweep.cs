using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <summary>Deletes recordings that became no request within a week. Several workers can run it at once.</summary>
public sealed partial class TranscriptSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<TranscriptSweep> logger)
{
    private const int BatchSize = 100;

    /// <returns>The number of deleted recordings. Zero when nothing is left to do.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var tenant in (await FindAsync(cancellationToken)).GroupBy(row => row.TenantId, row => row.Id))
        {
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            count += await services.GetRequiredService<ITenantSession>().ExecuteAsync(
                new TenantScope(tenant.Key, null), async token =>
                {
                    var context = services.GetRequiredService<ProteoDbContext>();
                    var removed = await context.RemoveTranscriptsAsync(
                        services.GetRequiredService<EventRecorder>(), [.. tenant], withSent: false, token);
                    await context.SaveChangesAsync(token);
                    return removed;
                }, cancellationToken);
        }

        if (count > 0)
        {
            LogRemoved(logger, count);
        }

        return count;
    }

    private async Task<List<OldRecording>> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var oldest = clock.GetUtcNow() - TranscriptQueries.Lifetime;
        return await scope.ServiceProvider.GetRequiredService<ProteoDbContext>().Transcripts.IgnoreQueryFilters()
            .Where(row => row.WorkOrderId == null && row.CreatedAt < oldest)
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new OldRecording(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Information, "Removed {Count} recordings that became no request.")]
    private static partial void LogRemoved(ILogger logger, int count);

    private sealed record OldRecording(Guid TenantId, Guid Id);
}
