using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Cleaning;

/// <summary>
/// Tells people once that a round of cleaning was not finished in time, and makes up once for a round that nobody began.
/// Several workers can run it at once.
/// </summary>
public sealed partial class CleaningDelaySweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<CleaningDelaySweep> logger)
{
    /// <returns>The number of late rounds that this run has handled.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, TellAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.CleaningRounds.IgnoreQueryFilters()
            .Where(row => row.NoticeAt <= now && !passed.Contains(row.RoundId))
            .OrderBy(row => row.NoticeAt).ThenBy(row => row.RoundId).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.RoundId)).ToListAsync(cancellationToken);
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
                var rows = await context.CleaningRounds.FromSql(
                    $"SELECT * FROM org.cleaning_rounds WHERE round_id = {due.Id} AND notice_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                row.NoticeAt = null;

                // After the end of a trial that allows only reading, people still hear of it.
                if (await services.GetRequiredService<TrialGate>().MayWriteAsync(token))
                {
                    await services.GetRequiredService<InspectionRoundMaker>().MakeUpAsync(row, now, token);
                }

                var users = await notifier.PlannersOfAsync(row.FacilityId, default, token);
                users.AddRange(await ResponsibleOfAsync(context, row.RoundId, token));
                notifier.NotifyAboutRound(
                    row.RoundId, $"cleaning_late:{row.RoundId}", actorUserId: null,
                    users.Distinct().Select(user => new NotificationTarget(user, NotificationKind.CleaningRoundLate)));
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>The people whose places are still open.</summary>
    private static Task<List<Guid>> ResponsibleOfAsync(
        ProteoDbContext context, Guid roundId, CancellationToken cancellationToken) =>
        context.Memberships.Where(member => context.InspectionRoundCheckpoints.Any(
            stop => stop.RoundId == roundId && stop.AssigneeId == member.Id && stop.Outcome == null
                && !context.Inspections.Any(
                    row => row.RoundCheckpointId == stop.Id && row.Status == InspectionStatus.HandedIn)))
            .Select(member => member.UserId).ToListAsync(cancellationToken);

    [LoggerMessage(LogLevel.Error, "Notice of cleaning round {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
