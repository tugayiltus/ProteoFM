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
    private const int MostLimits = 200;
    private const int UsualDays = 90;

    /// <summary>
    /// Only the readings that count. Each one is compared with the version of the limits that counted when it was taken, also
    /// a late one that opened no alarm. When there is too much, the newest part comes back, so that the limits of every point
    /// are in the answer.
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
            var begin = isCut ? readings[MostPoints - 1].ObservedAt : start;
            var limits = context.MeasurementLimits.AsNoTracking().Where(row => row.MeterId == id)
                .OrderByDescending(row => row.ValidFrom).ThenByDescending(row => row.Number);
            var versions = await limits.Where(row => row.ValidFrom > begin && row.ValidFrom < end)
                .Take(MostLimits + 1).ToListAsync(token);
            if (versions.Count > MostLimits)
            {
                isCut = true;
                versions.RemoveAt(MostLimits);
                begin = versions[^1].ValidFrom;
            }
            else if (await limits.FirstOrDefaultAsync(row => row.ValidFrom <= begin, token) is { } first)
            {
                versions.Add(first);
            }

            versions.Reverse();

            // Each alarm begins with a reading of its own, so there are not more of them than points, and one that goes on.
            var alarms = await context.MeasurementAlarms.AsNoTracking()
                .Where(row => row.MeterId == id && row.StartedAt < end && (row.EndedAt == null || row.EndedAt >= begin))
                .OrderByDescending(row => row.StartedAt).ThenByDescending(row => row.Id).Take(MostPoints + 1)
                .ToListAsync(token);
            alarms.Reverse();
            var points = readings.Take(MostPoints).Where(row => row.ObservedAt >= begin).Reverse().Select(row =>
            {
                var isOutside = versions.FindLast(limit => limit.ValidFrom <= row.ObservedAt)?.IsBrokenBy(row.Value);
                var alarm = isOutside == true ? alarms.Find(episode =>
                    episode.StartedAt <= row.ObservedAt && (episode.EndedAt is not { } ended || row.ObservedAt < ended)) : null;
                return new MeasurementPoint(row.Id, row.ObservedAt, row.Value, isOutside, alarm?.Id);
            }).ToList();

            return new MeasurementSeries(
                meter.Unit, start, end, isCut, points,
                await reader.DescribeLimitsAsync(versions, token),
                await reader.DescribeAlarmsAsync(alarms, grants, active.UserId, token));
        }, cancellationToken);
    }
}
