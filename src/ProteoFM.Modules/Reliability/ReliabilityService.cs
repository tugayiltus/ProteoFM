using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <param name="Due">The periods whose target is in the range and has passed.</param>
/// <param name="Done">How many of them have closed work.</param>
/// <param name="Share">Done of due, from 0 to 1, or null when nothing was due.</param>
public sealed record PlannedMaintenance(int Due, int Done, double? Share);

/// <param name="From">The first day of the range, or null for no beginning.</param>
/// <param name="To">The last day of the range, or null for no end.</param>
/// <param name="TimeZone">The time zone of the site, which the days belong to.</param>
/// <param name="ObservedFrom">
/// The first moment that counts: not before the asset came into use, and not before anybody could record something. Null
/// when no part of the range can be judged.
/// </param>
/// <param name="ObservedTo">The first moment that does not count any more, never later than now.</param>
/// <param name="IsRecorded">False when nobody ever recorded a downtime. Then the hours below are unknown.</param>
/// <param name="StandingHours">How long it stood still, planned or not.</param>
/// <param name="UnplannedHours">How long it stood still although nobody had planned it.</param>
/// <param name="Failures">How often it stopped unplanned in the range.</param>
/// <param name="HoursBetweenFailures">The running hours for each failure, or null without a failure.</param>
/// <param name="Maintenance">The planned maintenance of the range.</param>
/// <param name="CommissionedOn">The day on which the asset came into use, if it is known.</param>
/// <param name="AgeInDays">Counted from that day to today at the site, or null when the day is unknown.</param>
public sealed record AssetReliability(
    DateOnly? From, DateOnly? To, string TimeZone, DateTimeOffset? ObservedFrom, DateTimeOffset? ObservedTo,
    bool IsRecorded, double? StandingHours, double? UnplannedHours, int? Failures, double? HoursBetweenFailures,
    PlannedMaintenance Maintenance, DateOnly? CommissionedOn, int? AgeInDays);

/// <param name="Figures">The figures of the range.</param>
/// <param name="Stretches">When the asset ran and stood still, in order. Empty when that is unknown.</param>
public sealed record AssetReliabilityDetails(AssetReliability Figures, IReadOnlyList<ConditionStretch> Stretches);

/// <param name="Asset">The critical asset.</param>
/// <param name="FacilityId">Its site.</param>
/// <param name="Figures">The figures of the range.</param>
public sealed record CriticalAssetReliability(AssetReference Asset, Guid FacilityId, AssetReliability Figures);

/// <summary>Reads how reliable assets were. The repair time of the dashboard is another figure and is not touched.</summary>
public sealed class ReliabilityService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, TimeProvider clock)
{
    /// <summary>The range when the address names no day, with today as its last day.</summary>
    private const int DefaultDays = 30;

    /// <param name="active">The person.</param>
    /// <param name="id">The asset.</param>
    /// <param name="period">Whole days at the site, or null for the last days.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public Task<AssetReliabilityDetails> ReadAsync(
        ActiveSession active, Guid id, WorkPeriod? period, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, id, token);
            return (await ReadFiguresAsync([asset], period, active.UserId, token))[0];
        }, cancellationToken);

    /// <summary>The critical assets in use, without samples.</summary>
    public Task<Page<CriticalAssetReliability>> ListCriticalAsync(
        ActiveSession active, Guid? facilityId, WorkPeriod? period, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewReports, async (scope, token) =>
        {
            var rows = assets.Within(scope).Where(row => row.IsActive && row.SampleSetId == null
                && row.Criticality == Criticality.Critical && (facilityId == null || row.FacilityId == facilityId));
            var found = await rows.OrderBy(row => row.Code).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var figures = await ReadFiguresAsync(found, period, active.UserId, token);
            return new Page<CriticalAssetReliability>(
                [
                    .. found.Select((row, index) => new CriticalAssetReliability(
                        new AssetReference(row.Id, row.Code, row.Name, IsSample: false), row.FacilityId,
                        figures[index].Figures)),
                ],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The figures of assets that the caller has already limited to what the person sees, in their order.</summary>
    internal async Task<List<AssetReliabilityDetails>> ReadFiguresAsync(
        List<Asset> rows, WorkPeriod? period, Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var facilities = rows.Select(row => row.FacilityId).Distinct().ToList();
        var zones = await context.Facilities.AsNoTracking().Where(row => facilities.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.TimeZone, cancellationToken);
        var ranges = rows.ToDictionary(row => row.Id, row => RangeOf(period, zones[row.FacilityId], now));
        if (ranges.Count == 0)
        {
            return [];
        }

        var ids = ranges.Keys.ToList();
        var first = ranges.Values.Min(range => range.Start);
        var last = ranges.Values.Max(range => range.End);
        var earliest = await context.Downtimes.Where(row => ids.Contains(row.AssetId)).GroupBy(row => row.AssetId)
            .Select(group => new { group.Key, Start = group.Min(row => row.StartedAt) })
            .ToDictionaryAsync(row => row.Key, row => row.Start, cancellationToken);
        var stops = (await context.Downtimes.AsNoTracking()
            .Where(row => ids.Contains(row.AssetId) && row.StartedAt < last
                && (row.EndedAt == null || row.EndedAt >= first))
            .Select(row => new { row.AssetId, Stop = new Standstill(row.StartedAt, row.EndedAt, row.IsPlanned) })
            .ToListAsync(cancellationToken)).ToLookup(row => row.AssetId, row => row.Stop);
        // A period whose work this person may not know is not counted at all: as open or done it would tell about the work.
        // Before there is work, the type that the plan promises decides, as in the calendar.
        var known = context.WorkOrders.Within(context, userId);
        var limits = await context.ReadLimitsAsync(userId, cancellationToken);
        var seesAllTypes = limits is null;
        var types = limits?.ToList() ?? [];
        var due = (await (
            from occurrence in context.MaintenanceOccurrences
            join plan in context.MaintenancePlans on occurrence.PlanId equals plan.Id
            join revision in context.MaintenancePlanRevisions on occurrence.RevisionId equals revision.Id
            where ids.Contains(plan.AssetId) && occurrence.DueAt >= first && occurrence.DueAt < last
                && occurrence.State != MaintenanceOccurrenceState.Suspended
                && occurrence.State != MaintenanceOccurrenceState.Withdrawn
                && (occurrence.WorkOrderId == null
                    ? seesAllTypes || types.Contains(revision.WorkTypeId)
                    : known.Any(work => work.Id == occurrence.WorkOrderId))
            select new
            {
                plan.AssetId,
                occurrence.DueAt,
                IsDone = known.Any(
                    work => work.Id == occurrence.WorkOrderId && work.Status == WorkOrderStatus.Closed),
            }).ToListAsync(cancellationToken)).ToLookup(row => row.AssetId, row => (row.DueAt, row.IsDone));
        var outOfUse = await ReadOutOfUseAsync(rows, cancellationToken);

        return rows.ConvertAll(row =>
        {
            var range = ranges[row.Id];
            var ended = outOfUse.TryGetValue(row.Id, out var at) && at < range.End ? at : range.End;
            return Describe(
                row, range, new Observation(ended, earliest.TryGetValue(row.Id, out var start) ? start : null),
                [.. stops[row.Id]],
                [.. due[row.Id].Where(one => one.DueAt >= range.Start && one.DueAt < range.End).Select(one => one.IsDone)]);
        });
    }

    /// <summary>When the assets that nobody uses any more were taken out of use.</summary>
    private Task<Dictionary<Guid, DateTimeOffset>> ReadOutOfUseAsync(
        List<Asset> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Where(row => !row.IsActive).Select(row => row.Id).ToList();
        return context.AuditEvents
            .Where(row => row.SubjectType == AssetReader.Subject && row.Action == AssetReader.Deactivated
                && ids.Contains(row.SubjectId))
            .GroupBy(row => row.SubjectId)
            .Select(group => new { group.Key, At = group.Max(row => row.OccurredAt) })
            .ToDictionaryAsync(row => row.Key, row => row.At, cancellationToken);
    }

    private static Range RangeOf(WorkPeriod? period, string timeZone, DateTimeOffset now)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var days = period is null ? new WorkPeriod(today.AddDays(1 - DefaultDays), today)
            : period.IsToday ? new WorkPeriod(today, today)
            : period;
        var (start, end) = days.In(timeZone, now);
        return new Range(days, timeZone, today, start, end < now ? end : now);
    }

    private static AssetReliabilityDetails Describe(
        Asset asset, Range range, Observation observation, List<Standstill> stops, List<bool> maintenance)
    {
        var isInUse = asset.InstalledOn is not { } installedOn || installedOn <= range.Today;
        var from = isInUse
            ? Latest(range.Start, StartOf(asset, range.TimeZone, observation.FirstDowntime))
            : observation.End;
        var isObserved = from < observation.End;
        var figures = isObserved && observation.FirstDowntime is not null
            ? ReliabilityFigures.Between(from, observation.End, stops)
            : null;
        var done = maintenance.Count(isDone => isDone);
        var age = isInUse ? range.Today.DayNumber - asset.InstalledOn?.DayNumber : null;
        return new AssetReliabilityDetails(
            new AssetReliability(
                range.Days.From, range.Days.To, range.TimeZone, isObserved ? from : null,
                isObserved ? observation.End : null, observation.FirstDowntime is not null,
                figures?.Standing.TotalHours, figures?.Unplanned.TotalHours, figures?.Failures,
                figures?.BetweenFailures?.TotalHours,
                new PlannedMaintenance(
                    maintenance.Count, done, maintenance.Count == 0 ? null : (double)done / maintenance.Count),
                asset.InstalledOn, age),
            figures?.Stretches ?? []);
    }

    /// <summary>
    /// Before the asset was entered nobody could record anything, unless somebody did so later. Before it came into use
    /// it could not run.
    /// </summary>
    private static DateTimeOffset StartOf(Asset asset, string timeZone, DateTimeOffset? firstDowntime)
    {
        var known = firstDowntime < asset.CreatedAt ? firstDowntime.Value : asset.CreatedAt;
        // A day long before needs no moment, and the first days of the calendar have none in every time zone.
        return asset.InstalledOn is { } day && day.DayNumber + 1 >= DateOnly.FromDateTime(known.UtcDateTime).DayNumber
            ? Latest(known, new WorkPeriod(day, day).In(timeZone, known).Start)
            : known;
    }

    private static DateTimeOffset Latest(DateTimeOffset one, DateTimeOffset other) => one > other ? one : other;

    private sealed record Range(
        WorkPeriod Days, string TimeZone, DateOnly Today, DateTimeOffset Start, DateTimeOffset End);

    private sealed record Observation(DateTimeOffset End, DateTimeOffset? FirstDowntime);
}
