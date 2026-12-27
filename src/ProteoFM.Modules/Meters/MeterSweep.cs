using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Meters;

/// <summary>Asks for the readings whose time has come, in every organization. Several workers can run it at once.</summary>
public sealed partial class MeterSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<MeterSweep> logger)
{
    private const int BatchSize = 100;

    /// <returns>The number of meters that this run handled.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        var seen = new List<Guid>();
        List<DueMeter> batch;
        do
        {
            batch = await FindAsync(seen, cancellationToken);
            foreach (var due in batch)
            {
                try
                {
                    count += await SettleAsync(due, cancellationToken) ? 1 : 0;
                }
                catch (Exception error) when (!cancellationToken.IsCancellationRequested)
                {
                    // The others do not wait for it. The next run tries it again. The message can hold personal data.
                    LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);
                }
            }

            // What failed stays due. Without the next batch it would keep the others out in every run.
            seen.AddRange(batch.Select(due => due.Id));
        }
        while (batch.Count == BatchSize);

        return count;
    }

    private async Task<List<DueMeter>> FindAsync(List<Guid> seen, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.Meters.IgnoreQueryFilters().Where(row => row.AskAt <= now && !seen.Contains(row.Id))
            .OrderBy(row => row.AskAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new DueMeter(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster, or when the trial is over and nothing changes.</returns>
    private async Task<bool> SettleAsync(DueMeter due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var settlement = services.GetRequiredService<MeterSettlement>();
        var gate = services.GetRequiredService<TrialGate>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                if (!await gate.MayWriteAsync(token))
                {
                    return false;
                }

                var meters = await context.Meters.FromSql(
                    $"""
                    SELECT * FROM org.meters WHERE id = {due.Id} AND ask_at <= {now}
                    FOR UPDATE SKIP LOCKED
                    """).ToListAsync(token);
                if (meters is not [var meter])
                {
                    return false;
                }

                await settlement.AskAsync(meter, now, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The reading of meter {Id} could not be asked for: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);

    private sealed record DueMeter(Guid TenantId, Guid Id);
}
