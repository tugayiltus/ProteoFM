using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Does what has to happen at a certain time, in every organization. Several workers can run it at once.</summary>
public sealed partial class DueSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DueSweep> logger)
{
    private const int BatchSize = 100;

    /// <returns>The number of records that this run changed.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var due in await FindAsync(cancellationToken))
        {
            try
            {
                count += await BringBackAsync(due, cancellationToken) ? 1 : 0;
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                // The others do not wait for it. The next run tries it again. The message can hold personal data.
                LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);
            }
        }

        return count;
    }

    private async Task<List<DueRow>> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.WorkOrders.IgnoreQueryFilters().Where(row => row.PostponedUntil <= now)
            .OrderBy(row => row.PostponedUntil).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new DueRow(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <summary>Gives postponed work back to its person, or to the queue when that person can no longer do it.</summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> BringBackAsync(DueRow due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var rules = scope.ServiceProvider.GetRequiredService<AssignmentRules>();
        var events = scope.ServiceProvider.GetRequiredService<EventRecorder>();
        var slaClock = scope.ServiceProvider.GetRequiredService<SlaClock>();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.WorkOrders.FromSql(
                    $"SELECT * FROM org.work_orders WHERE id = {due.Id} AND postponed_until <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                if (!await rules.TechniciansOf(row.FacilityId).AnyAsync(member => member.Id == row.AssigneeId, token))
                {
                    row.AssigneeId = null;
                }

                row.Status = WorkOrderRules.StatusFor(row.AssigneeId);
                row.PostponedUntil = null;
                await slaClock.FollowAsync(row, token);
                row.Version++;
                events.Audit("work_order.postponement_ended", WorkOrder.Subject, row.Id, null);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Due record {Id} could not be handled: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);

    private sealed record DueRow(Guid TenantId, Guid Id);
}
