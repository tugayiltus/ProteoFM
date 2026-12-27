using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>
/// Raises the points of a patrol that nobody visited in its time. Several workers can run it at once, and each point is
/// raised once.
/// </summary>
public sealed partial class PatrolSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PatrolSweep> logger)
{
    /// <returns>The number of patrols that this run has handled.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, RaiseAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.PatrolRounds.IgnoreQueryFilters()
            .Where(row => row.NoticeAt <= now && !passed.Contains(row.RoundId))
            .OrderBy(row => row.NoticeAt).ThenBy(row => row.RoundId).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.RoundId)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> RaiseAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.PatrolRounds.FromSql(
                    $"SELECT * FROM org.patrol_rounds WHERE round_id = {due.Id} AND notice_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                var checkpoints = await context.InspectionRoundCheckpoints.AsNoTracking()
                    .Where(stop => stop.RoundId == row.RoundId).ToListAsync(token);
                await services.GetRequiredService<PatrolMisses>().RaiseAsync(row, checkpoints, userId: null, now, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Points of patrol {Id} could not be raised: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
