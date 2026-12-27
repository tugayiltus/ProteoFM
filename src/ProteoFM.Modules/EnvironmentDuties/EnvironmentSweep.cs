using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>
/// Opens a case for each period without a record and for each document that ended, and reminds of documents that end soon.
/// Several workers can run it at once, and as often as they want.
/// </summary>
public sealed partial class EnvironmentSweep(
    IServiceScopeFactory scopes, TimeProvider clock, ILogger<EnvironmentSweep> logger)
{
    /// <returns>The number of obligations that this run has looked at.</returns>
    public Task<int> RunAsync(CancellationToken cancellationToken) => DueRecords.HandleAsync(
        FindAsync, LookAsync, (due, error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace),
        cancellationToken);

    private async Task<List<DueRecord>> FindAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.EnvironmentObligations.IgnoreQueryFilters()
            .Where(row => row.NextLookAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.NextLookAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Saves the late periods first and on their own. A fault with a document then takes no case away. It is logged, and
    /// the obligation stays due, so the next run tries its documents again.
    /// </summary>
    /// <returns>False when another worker or a person was faster.</returns>
    private async Task<bool> LookAsync(DueRecord due, CancellationToken cancellationToken) =>
        await HoldAsync(due, OpenLateAsync, cancellationToken)
        && await HoldAsync(due, LookAtDocumentsAsync, cancellationToken);

    /// <summary>Does one step in a transaction of its own, while nobody else changes the obligation.</summary>
    private async Task<bool> HoldAsync(
        DueRecord due, Func<IServiceProvider, EnvironmentObligation, DateTimeOffset, CancellationToken, Task> step,
        CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await services.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.EnvironmentObligations.FromSql(
                    $"SELECT * FROM org.environment_obligations WHERE id = {due.Id} AND next_look_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                await step(services, row, now, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    private static async Task OpenLateAsync(
        IServiceProvider services, EnvironmentObligation obligation, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<ProteoDbContext>();
        var cases = services.GetRequiredService<EnvironmentCases>();
        var zone = await context.FindZoneAsync(obligation.FacilityId, cancellationToken);
        var known = await context.EnvironmentPeriods.Where(row => row.ObligationId == obligation.Id)
            .Select(row => new
            {
                Period = row,
                HasCase = context.EnvironmentBreaches.Any(
                    breach => breach.PeriodId == row.Id && breach.Kind == EnvironmentBreachKind.Late),
            }).ToDictionaryAsync(row => row.Period.FirstDay, cancellationToken);
        foreach (var span in obligation.SpansUntil(zone, now))
        {
            var found = known.GetValueOrDefault(span.FirstDay);
            if ((found?.Period.DueAt ?? span.DueAt) > now || found is { Period.RecordedAt: not null } or { HasCase: true })
            {
                continue;
            }

            await cases.OpenLateAsync(
                obligation, found?.Period ?? context.AddPeriod(obligation, span), cancellationToken);
        }
    }

    private static async Task LookAtDocumentsAsync(
        IServiceProvider services, EnvironmentObligation obligation, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var context = services.GetRequiredService<ProteoDbContext>();
        var cases = services.GetRequiredService<EnvironmentCases>();
        var notifier = services.GetRequiredService<Notifier>();
        var zone = await context.FindZoneAsync(obligation.FacilityId, cancellationToken);
        foreach (var document in await context.FindOpenDocumentsAsync(obligation, cancellationToken))
        {
            var last = document.ValidUntil!.Value;
            if (EnvironmentLooks.EndOf(last, zone) <= now)
            {
                await cases.OpenLapsedAsync(obligation, document, cancellationToken);
            }
            else if (document.RemindedAt is null && EnvironmentLooks.ReminderAt(last, zone) <= now)
            {
                document.RemindedAt = now;
                var users = await notifier.PlannersOfAsync(obligation.FacilityId, default, cancellationToken);
                notifier.NotifyAboutEnvironment(
                    obligation.Id, $"environment_document_ending:{document.Id}", actorUserId: null,
                    users.Select(user => new NotificationTarget(user, NotificationKind.EnvironmentDocumentEnding)));
            }
        }

        // It reads the stored rows. The version stays, so a change that somebody has open can still be saved.
        await context.SaveChangesAsync(cancellationToken);
        await context.ScheduleLookAsync(obligation, cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Environment obligation {Id} could not be looked at: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
