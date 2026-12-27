using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Controls;

/// <summary>Reminds of controls that are due soon. Several workers can run it at once.</summary>
public sealed partial class ControlSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ControlSweep> logger)
{
    /// <summary>How long the worker waits before it looks at an asset out of use again. The due day stays.</summary>
    internal static readonly TimeSpan PauseWhileOutOfUse = TimeSpan.FromDays(1);

    /// <returns>The number of reminders that this run has handled.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, TellAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.ControlPlans.IgnoreQueryFilters()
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
        var notifier = services.GetRequiredService<Notifier>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.ControlPlans.FromSql(
                    $"SELECT * FROM org.control_plans WHERE id = {due.Id} AND next_notice_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                // The version stays, so a form that somebody has open can still be saved.
                row.NextNoticeAt = await TellAsync(context, notifier, row, token) ? null : now + PauseWhileOutOfUse;
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>The inspector who is a member, and whoever plans at the present site of the asset.</summary>
    /// <returns>False when the asset is out of use. Then nobody is told.</returns>
    private static async Task<bool> TellAsync(
        ProteoDbContext context, Notifier notifier, ControlPlan plan, CancellationToken cancellationToken)
    {
        var asset = await context.Assets.Where(asset => asset.Id == plan.AssetId)
            .Select(asset => new { asset.FacilityId, asset.IsActive }).SingleAsync(cancellationToken);
        if (!asset.IsActive)
        {
            return false;
        }

        var users = await context.Memberships.Where(member => member.Id == plan.InspectorId)
            .Select(member => member.UserId).ToListAsync(cancellationToken);
        users.AddRange(await notifier.PlannersOfAsync(asset.FacilityId, default, cancellationToken));
        notifier.NotifyAboutControl(
            plan.Id, $"control_due:{plan.Id}:{plan.NextDueOn:yyyy-MM-dd}:{plan.Version}",
            users.Select(user => new NotificationTarget(user, NotificationKind.ControlDue)));
        return true;
    }

    [LoggerMessage(LogLevel.Error, "Reminder of control plan {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
