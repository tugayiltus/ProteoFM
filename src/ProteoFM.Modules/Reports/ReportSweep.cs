using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>
/// Starts the planned reports whose time has come, and tries failed deliveries again. Several workers can run it at once.
/// </summary>
public sealed partial class ReportSweep(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ReportSweep> logger)
{
    /// <returns>The number of schedules and deliveries that this run has handled.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken) =>
        await DueRecords.HandleAsync(FindSchedulesAsync, StartAsync, Log, cancellationToken)
        + await DueRecords.HandleAsync(FindFailedAsync, RepeatAsync, Log, cancellationToken);

    private void Log(DueRecord due, Exception error) => LogFailure(logger, due.Id, error.GetType().Name, error.StackTrace);

    private async Task<List<DueRecord>> FindSchedulesAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.ReportSchedules.IgnoreQueryFilters()
            .Where(row => row.NextRunAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.NextRunAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    private async Task<List<DueRecord>> FindFailedAsync(List<Guid> passed, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        return await context.ReportRuns.IgnoreQueryFilters()
            .Where(row => row.NextTryAt <= now && !passed.Contains(row.Id))
            .OrderBy(row => row.NextTryAt).ThenBy(row => row.Id).Take(DueRecords.BatchSize)
            .Select(row => new DueRecord(row.TenantId, row.Id)).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker or the owner was faster.</returns>
    private async Task<bool> StartAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var events = scope.ServiceProvider.GetRequiredService<EventRecorder>();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.ReportSchedules.FromSql(
                    $"SELECT * FROM org.report_schedules WHERE id = {due.Id} AND next_run_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var row])
                {
                    return false;
                }

                await StartAsync(context, events, row, now, token);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>One period for each call. After a pause of the worker the missed periods follow one after another.</summary>
    private static async Task StartAsync(
        ProteoDbContext context, EventRecorder events, ReportSchedule schedule, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var report = ReportCatalogue.Find(schedule.ReportId)!;
        var owner = await context.Memberships.Where(row => row.UserId == schedule.UserId).Select(row => row.Id)
            .ToListAsync(cancellationToken);
        var members = await context.ReadReportMembersAsync([.. owner, .. schedule.RecipientIds], cancellationToken);
        var sites = await context.ReadReportSitesAsync(schedule.Filter, cancellationToken);
        if (members.Find(member => member.UserId == schedule.UserId)?.CanOpen(report, sites) != true)
        {
            (schedule.State, schedule.NextRunAt) = (ReportScheduleState.OwnerWithoutRight, null);
            return;
        }

        var zone = await context.FindZoneAsync(schedule.FacilityId, cancellationToken);
        var runDay = zone.DayOf(schedule.NextRunAt!.Value);
        var (from, to) = ReportCalendar.PeriodOf(runDay, schedule.Frequency, report.LooksAhead);

        // A schedule that was moved to a later hour of the same day must not deliver the same period again.
        var served = await context.ReportRuns
            .Where(row => row.ScheduleId == schedule.Id && row.PeriodFrom == from && row.PeriodTo == to)
            .Select(row => row.RecipientId).ToListAsync(cancellationToken);
        foreach (var member in members.Where(
                     member => schedule.RecipientIds.Contains(member.MembershipId) && !served.Contains(member.UserId)))
        {
            var run = new ReportRun
            {
                Id = Guid.CreateVersion7(),
                TenantId = schedule.TenantId,
                ScheduleId = schedule.Id,
                OwnerId = schedule.UserId,
                RecipientId = member.UserId,
                Name = schedule.Name,
                ReportId = schedule.ReportId,
                Filter = report.Time is ReportTime.Now ? schedule.Filter : schedule.Filter with { From = from, To = to },
                Format = schedule.Format,
                Language = schedule.Language,
                PeriodFrom = from,
                PeriodTo = to,
                CreatedAt = now,
            };
            context.Add(run);
            ReportDelivery.Request(events, run);
        }

        var next = ReportCalendar.NextDay(runDay, schedule.Frequency, schedule.Day);
        if (next > schedule.ValidUntil)
        {
            (schedule.State, schedule.NextRunAt) = (ReportScheduleState.Ended, null);
        }
        else
        {
            schedule.NextRunAt = ReportCalendar.MomentOf(next, schedule.Minute, zone);
        }
    }

    /// <returns>False when another worker or the owner was faster.</returns>
    private async Task<bool> RepeatAsync(DueRecord due, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var events = scope.ServiceProvider.GetRequiredService<EventRecorder>();
        var now = clock.GetUtcNow();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(due.TenantId, null),
            async token =>
            {
                var rows = await context.ReportRuns.FromSql(
                    $"SELECT * FROM org.report_runs WHERE id = {due.Id} AND next_try_at <= {now} FOR UPDATE SKIP LOCKED")
                    .ToListAsync(token);
                if (rows is not [var run])
                {
                    return false;
                }

                ReportDelivery.Repeat(events, run);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "Planned report {Id} could not be started: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
