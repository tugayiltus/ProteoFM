using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Notifications;

/// <summary>Reminds people of work at the time a planner has set. Several workers can run it at once.</summary>
public sealed partial class ReminderSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<ReminderSweep> logger)
{
    /// <returns>The number of reminders that this run has handled.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, RemindAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.WorkOrders.IgnoreQueryFilters()
            .Where(row => row.RemindAt <= now && row.RemindedAt == null && !passed.Contains(row.Id))
            .OrderBy(row => row.RemindAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> RemindAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var notifier = services.GetRequiredService<Notifier>();
        var access = services.GetRequiredService<WorkOrderAccess>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.WorkOrders.FromSql(
                    $"SELECT * FROM org.work_orders WHERE id = {due.Id} AND remind_at <= {now} AND reminded_at IS NULL FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [{ RemindAt: { } time } row])
                {
                    return false;
                }

                // The version stays, so a form that somebody has open can still be saved.
                row.RemindedAt = now;
                if (!WorkOrderRules.IsFinished(row.Status))
                {
                    var people = await notifier.AssigneeOfAsync(row, token);
                    if (people is not [var assignee] || !await access.CanSeeAsync(assignee, row.Id, token))
                    {
                        people = await notifier.PlannersOfAsync(row, token);
                    }

                    notifier.Notify(
                        row, $"reminder:{row.Id}:{time.UtcTicks}:{now.UtcTicks}", actorUserId: null,
                        people.Select(user => new NotificationTarget(user, NotificationKind.Reminder)));
                }

                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Reminder of record {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
