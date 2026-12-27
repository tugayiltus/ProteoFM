using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>Deletes the visitors whose retention time is over.</summary>
public sealed partial class VisitorSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<VisitorSweep> logger)
{
    /// <returns>The number of visitors that this run has deleted.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, DeleteAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.SecurityVisitors.IgnoreQueryFilters()
            .Where(row => row.ClearAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.ClearAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> DeleteAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token => await context.SecurityVisitors.Where(row => row.Id == due.Id && row.ClearAt <= now)
                .ExecuteDeleteAsync(token) == 1,
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Visitor {Id} could not be deleted: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
