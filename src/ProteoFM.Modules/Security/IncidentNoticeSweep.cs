using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>Tells the next level when nobody has answered an incident. Several workers can run it at once.</summary>
public sealed partial class IncidentNoticeSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<IncidentNoticeSweep> logger)
{
    /// <returns>The number of notices that this run has sent.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, TellAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.SecurityIncidents.IgnoreQueryFilters()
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
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.SecurityIncidents.FromSql(
                    $"SELECT * FROM org.security_incidents WHERE id = {due.Id} AND next_notice_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                var last = await context.SecurityIncidentNotices.Where(notice => notice.IncidentId == row.Id)
                    .Select(notice => notice.Level).ToListAsync(token);
                await services.GetRequiredService<IncidentNotices>()
                    .TellAsync(row, last.Max() + 1, userId: null, now, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The next notice of incident {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
