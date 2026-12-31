using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <summary>Deletes old runs that became no note (ADR-0085). Several workers can run it at once.</summary>
public sealed partial class AnalysisSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AnalysisSweep> logger)
{
    private const int BatchSize = 100;

    /// <returns>The number of deleted runs. Zero when nothing is left to do.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var tenant in (await FindAsync(cancellationToken)).GroupBy(row => row.TenantId, row => row.Id))
        {
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            Guid[] ids = [.. tenant];
            count += await services.GetRequiredService<ITenantSession>().ExecuteAsync(
                new TenantScope(tenant.Key, null),
                token => services.GetRequiredService<ProteoDbContext>().AnalysisRuns.Where(row => ids.Contains(row.Id))
                    .RemoveAsync(token),
                cancellationToken);
        }

        if (count > 0)
        {
            LogRemoved(logger, count);
        }

        return count;
    }

    private async Task<List<OldRun>> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var oldest = clock.GetUtcNow() - AnalysisQueries.Lifetime;
        return await scope.ServiceProvider.GetRequiredService<ProteoDbContext>().AnalysisRuns.IgnoreQueryFilters()
            .Where(row => row.Decision != InsightDecision.Accepted && row.CreatedAt < oldest)
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new OldRun(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Information, "Removed {Count} explanations that became no note.")]
    private static partial void LogRemoved(ILogger logger, int count);

    private sealed record OldRun(Guid TenantId, Guid Id);
}
