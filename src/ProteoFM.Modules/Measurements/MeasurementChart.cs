using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Measurements;

/// <summary>The values of a period with the limits and the alarms that belong to them.</summary>
public sealed class MeasurementChart(
    ProteoDbContext context, OrganizationAccess access, MeasurementReader reader, TimeProvider clock)
{
    private const int MostPoints = 2000;
    private const int UsualDays = 90;

    /// <summary>
    /// Only the readings that count. Each one is compared with the version of the limits that counted when it was taken, also
    /// a late one that opened no alarm.
    /// </summary>
    /// <param name="active">The person.</param>
    /// <param name="id">The measurement.</param>
    /// <param name="from">The beginning. Null means 90 days before the end.</param>
    /// <param name="to">The end, which does not belong to it. Null means now and the present reading.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public Task<MeasurementSeries> ReadAsync(
        ActiveSession active, Guid id, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);

        // A reading of this moment belongs to the chart of now.
        var end = to?.ToUniversalTime() ?? clock.GetUtcNow().AddTicks(TimeSpan.TicksPerMillisecond);
        var start = from?.ToUniversalTime()
            ?? (end - DateTimeOffset.MinValue > TimeSpan.FromDays(UsualDays) ? end.AddDays(-UsualDays) : end);
        if (start >= end)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["to"] = ["measurement.period_order"] });
        }

        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var meter = await reader.FindAsync(MeasurementReader.ScopeOf(grants), id, token);
            var readings = await context.CountingReadings(id).AsNoTracking()
                .Where(row => row.ObservedAt >= start && row.ObservedAt < end).LatestFirst(meter.Kind).Take(MostPoints + 1)
                .Select(row => new { row.Id, row.ObservedAt, row.Value }).ToListAsync(token);
            var isCut = readings.Count > MostPoints;
            var versions = await context.MeasurementLimits.AsNoTracking()
                .Where(row => row.MeterId == id && row.ValidFrom < end).OrderBy(row => row.ValidFrom)
                .ThenBy(row => row.Number).ToListAsync(token);
            var alarms = await context.MeasurementAlarms.AsNoTracking()
                .Where(row => row.MeterId == id && row.StartedAt < end && (row.EndedAt == null || row.EndedAt >= start))
                .OrderBy(row => row.StartedAt).ThenBy(row => row.Id).ToListAsync(token);
            var points = readings.Take(MostPoints).Reverse().Select(row =>
            {
                var isOutside = versions.FindLast(limit => limit.ValidFrom <= row.ObservedAt)?.IsBrokenBy(row.Value);
                var alarm = isOutside == true ? alarms.Find(episode =>
                    episode.StartedAt <= row.ObservedAt && (episode.EndedAt is not { } ended || row.ObservedAt < ended)) : null;
                return new MeasurementPoint(row.Id, row.ObservedAt, row.Value, isOutside, alarm?.Id);
            }).ToList();

            // The version that counted at the beginning, and those after it.
            var first = Math.Max(0, versions.FindLastIndex(limit => limit.ValidFrom <= start));
            return new MeasurementSeries(
                meter.Unit, start, end, isCut, points,
                await reader.DescribeLimitsAsync(versions.GetRange(first, versions.Count - first), token),
                await reader.DescribeAlarmsAsync(alarms, grants, active.UserId, token));
        }, cancellationToken);
    }
}
