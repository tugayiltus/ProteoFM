using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Telemetry;

/// <summary>Shows the trend of a channel or of a meter, and the energy use of the sites and their assets.</summary>
public sealed class SeriesReader(
    ProteoDbContext context, OrganizationAccess access, ChannelReader channels, SeriesCalculator calculator,
    TimeProvider clock)
{
    private const int MostDaysByHour = 31;
    private const int MostDaysByDay = 366;

    /// <summary>The energy report reads the samples of many meters at once.</summary>
    private const int MostDaysOfEnergy = 31;

    private const int DaysOfSubmeters = 7;

    /// <summary>One channel alone, also one that is only for comparison.</summary>
    public Task<Series> ReadChannelAsync(
        ActiveSession active, Guid id, DateOnly from, DateOnly to, SeriesStep step, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var period = Check(from, to, MostDaysOf(step));
            var channel = await channels.FindAsync(scope, id, token);
            var place = (await channels.ReadMetersAsync([channel.MeterId], token))[channel.MeterId];
            var zone = await context.FindZoneAsync(place.Meter.FacilityId, token);
            var (start, end) = period.In(zone.Id, clock.GetUtcNow());
            return await ReadAsync(
                place.Meter, zone, period, step, [ChannelSpan.Of(channel, place.Meter, place.IntervalDays, start, end)], token);
        }, cancellationToken);

    /// <summary>The meter with the channel that counted at each time. Another channel never adds something (A25).</summary>
    public Task<Series> ReadMeterAsync(
        ActiveSession active, Guid id, DateOnly from, DateOnly to, SeriesStep step, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var period = Check(from, to, MostDaysOf(step));
            var seen = channels.Meters(scope);
            if (!await context.Channels.AnyAsync(row => row.MeterId == id && seen.Any(meter => meter.Id == id), token))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            var place = (await channels.ReadMetersAsync([id], token))[id];
            var zone = await context.FindZoneAsync(place.Meter.FacilityId, token);
            var (start, end) = period.In(zone.Id, clock.GetUtcNow());
            var history = await ReadHistoryAsync([id], token);
            return await ReadAsync(
                place.Meter, zone, period, step, SpansOf(history[id], place.Meter, place.IntervalDays, start, end), token);
        }, cancellationToken);

    public Task<EnergyReport> ReadEnergyAsync(
        ActiveSession active, DateOnly from, DateOnly to, Guid? facilityId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var period = Check(from, to, MostDaysOfEnergy);
            var ids = await channels.Meters(scope, facilityId)
                .Where(meter => meter.Kind == MeterKind.Counter
                    && context.Channels.Any(row => row.MeterId == meter.Id && row.Quantity == Quantity.Energy))
                .Select(meter => meter.Id).ToListAsync(token);
            var places = await channels.ReadMetersAsync(ids, token);
            var history = await ReadHistoryAsync(ids, token);
            var siteIds = places.Values.Select(row => row.Meter.FacilityId).Distinct().ToList();
            var sites = await context.Facilities.AsNoTracking().Where(row => siteIds.Contains(row.Id))
                .OrderBy(row => row.Name).ThenBy(row => row.Id)
                .Select(row => new { row.Id, row.Name, row.TimeZone }).ToListAsync(token);
            var uses = new List<EnergyOfMeter>();

            // The same days begin at another moment in another zone, so each zone is summed by itself.
            foreach (var zone in sites.GroupBy(row => row.TimeZone))
            {
                var (start, end) = period.In(zone.Key, clock.GetUtcNow());
                var inZone = zone.Select(row => row.Id).ToHashSet();
                var spans = places.Values.Where(row => inZone.Contains(row.Meter.FacilityId))
                    .SelectMany(row => SpansOf(history[row.Meter.Id], row.Meter, row.IntervalDays, start, end)).ToList();
                var sums = await calculator.SumAsync(spans, [start, end], SampleUnits.KilowattHour, token);
                uses.AddRange(spans.Zip(sums, (span, parts) => (span.Meter, Sum: parts[0])).GroupBy(row => row.Meter)
                    .Select(row => new EnergyOfMeter(
                        row.Key, history[row.Key.Id].Last().Channel.IsSubmeter, [.. row.Select(part => part.Sum)])));
            }

            return new EnergyReport(
                from, to, SampleUnits.KilowattHour,
                sites.ConvertAll(site =>
                {
                    // A submeter counts what the main meter of the site counts too.
                    var sum = Totals.Of(uses.Where(row => row.Meter.FacilityId == site.Id && !row.IsSubmeter));
                    return new EnergyOfFacility(
                        site.Id, site.Name, site.TimeZone, sum.Use, sum.UseInGaps, sum.GapSeconds, sum.IsComplete);
                }),
                [
                    .. uses.Where(row => row.Meter.Asset is not null)
                        .GroupBy(row => (row.Meter.FacilityId, Asset: row.Meter.Asset!, row.IsSubmeter))
                        .OrderBy(row => row.Key.Asset.Code, StringComparer.Ordinal).ThenBy(row => row.Key.IsSubmeter)
                        .Select(row =>
                        {
                            var sum = Totals.Of(row);
                            return new EnergyOfAsset(
                                row.Key.FacilityId, row.Key.Asset, row.Key.IsSubmeter, sum.Use, sum.UseInGaps,
                                sum.GapSeconds, sum.IsComplete);
                        }),
                ]);
        }, cancellationToken);

    /// <summary>What each submeter of an asset counted in the last days, until now. A meter without a channel in use is left out.</summary>
    internal async Task<IReadOnlyList<SubmeterUse>> ReadSubmetersAsync(
        AccessScope scope, Guid assetId, CancellationToken cancellationToken)
    {
        var ids = await channels.Meters(scope)
            .Where(meter => meter.AssetId == assetId && meter.Kind == MeterKind.Counter
                && context.Channels.Any(row => row.MeterId == meter.Id && row.IsActive))
            .Select(meter => meter.Id).ToListAsync(cancellationToken);
        var history = await ReadHistoryAsync(ids, cancellationToken);
        var places = await channels.ReadMetersAsync(
            [.. history.Where(row => row.Last().Channel.IsSubmeter).Select(row => row.Key)], cancellationToken);
        var end = clock.GetUtcNow();
        var start = end.AddDays(-DaysOfSubmeters);
        var uses = new List<SubmeterUse>();
        foreach (var unit in places.Values.GroupBy(row => row.Meter.Unit))
        {
            var spans = unit.SelectMany(row => SpansOf(history[row.Meter.Id], row.Meter, row.IntervalDays, start, end)).ToList();
            var sums = await calculator.SumAsync(spans, [start, end], unit.Key, cancellationToken);
            uses.AddRange(spans.Zip(sums, (span, parts) => (span.Meter, Sum: parts[0])).GroupBy(row => row.Meter, row => row.Sum)
                .Select(row =>
                {
                    var sum = Totals.Of(row);
                    return new SubmeterUse(
                        row.Key.Id, row.Key.Name, unit.Key, sum.Use, sum.UseInGaps, sum.GapSeconds, sum.IsComplete);
                }));
        }

        return [.. uses.OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.Id)];
    }

    private static int MostDaysOf(SeriesStep step) => step is SeriesStep.Hour ? MostDaysByHour : MostDaysByDay;

    private static WorkPeriod Check(DateOnly from, DateOnly to, int mostDays)
    {
        var period = WorkPeriod.Read(null, from, to)!;
        if (to.DayNumber - from.DayNumber >= mostDays)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["to"] = ["channel.range"] });
        }

        return period;
    }

    /// <summary>Each channel from the moment when it was chosen until the next choice.</summary>
    private static List<ChannelSpan> SpansOf(
        IEnumerable<Chosen> history, ChannelMeter meter, int intervalDays, DateTimeOffset start, DateTimeOffset end)
    {
        var choices = history.ToList();
        var spans = new List<ChannelSpan>();
        for (var index = 0; index < choices.Count; index++)
        {
            // Nobody decided against the first channel, so it also counts for the time before somebody set it up.
            var from = index == 0 || choices[index].ValidFrom < start ? start : choices[index].ValidFrom;
            var until = index + 1 < choices.Count && choices[index + 1].ValidFrom < end ? choices[index + 1].ValidFrom : end;
            if (from < until)
            {
                spans.Add(ChannelSpan.Of(choices[index].Channel, meter, intervalDays, from, until));
            }
        }

        return spans;
    }

    private static List<DateTimeOffset> StartsOf(WorkPeriod period, SeriesStep step, string zone, DateTimeOffset now)
    {
        var (start, end) = period.In(zone, now);
        var starts = new List<DateTimeOffset>();
        if (step is SeriesStep.Hour)
        {
            for (var time = start; time < end; time = time.AddHours(1))
            {
                starts.Add(time);
            }
        }
        else
        {
            for (var day = period.From!.Value; day <= period.To; day = day.AddDays(1))
            {
                starts.Add(new WorkPeriod(day, day).In(zone, now).Start);
            }
        }

        starts.Add(end);
        return starts;
    }

    private async Task<Series> ReadAsync(
        ChannelMeter meter, TimeZoneInfo zone, WorkPeriod period, SeriesStep step, List<ChannelSpan> spans,
        CancellationToken cancellationToken)
    {
        var starts = StartsOf(period, step, zone.Id, clock.GetUtcNow());
        var sums = await calculator.SumAsync(spans, starts, meter.Unit, cancellationToken);
        var parts = Enumerable.Range(0, starts.Count - 1)
            .Select(index => SeriesSum.Of(sums.Select(row => row[index]))).ToList();
        var total = Totals.Of(parts);
        var isCounter = meter.Kind is MeterKind.Counter;
        return new Series(
            meter, meter.Unit, zone.Id, step, isCounter ? total.Use : null, isCounter ? total.UseInGaps : 0,
            total.GapSeconds, total.IsComplete,
            spans.ConvertAll(row => new SeriesSource(row.Channel.Id, row.Channel.Name, row.FromAt, row.UntilAt)),
            [.. parts.Select((row, index) => row.Describe(starts[index], starts[index + 1], isCounter))]);
    }

    /// <summary>The choices of each meter, from the first one to the last.</summary>
    private async Task<ILookup<Guid, Chosen>> ReadHistoryAsync(
        IReadOnlyCollection<Guid> meterIds, CancellationToken cancellationToken) =>
        (await (
            from choice in context.ChannelChoices.AsNoTracking()
            join channel in context.Channels.AsNoTracking() on choice.ChannelId equals channel.Id
            where meterIds.Contains(choice.MeterId)
            orderby choice.ValidFrom, choice.Id
            select new { channel, choice.ValidFrom }).ToListAsync(cancellationToken))
        .ToLookup(row => row.channel.MeterId, row => new Chosen(row.channel, row.ValidFrom));

    private sealed record Chosen(Channel Channel, DateTimeOffset ValidFrom);

    private sealed record EnergyOfMeter(ChannelMeter Meter, bool IsSubmeter, IReadOnlyList<SeriesSum> Sums);

    /// <param name="Use">Empty when nothing is known.</param>
    /// <param name="UseInGaps">What the counters went on during gaps.</param>
    /// <param name="GapSeconds">The longest gap of one of them, because the gaps of two meters are the same hours.</param>
    /// <param name="IsComplete">Something is known, there is no gap, and no channel was off.</param>
    private sealed record Totals(decimal? Use, decimal UseInGaps, long GapSeconds, bool IsComplete)
    {
        public static Totals Of(IEnumerable<SeriesSum> sums)
        {
            var rows = sums.ToList();
            var known = rows.Select(row => row.Use).OfType<decimal>().ToList();
            var gap = rows.Sum(row => row.GapSeconds);
            return new Totals(
                known.Count == 0 ? null : SeriesSum.Rounded(known.Sum()),
                SeriesSum.Rounded(rows.Sum(row => row.UseInGaps))!.Value, gap, known.Count > 0 && gap == 0 && !rows.Exists(row => row.IsPartlyOff));
        }

        public static Totals Of(IEnumerable<EnergyOfMeter> meters)
        {
            var rows = meters.Select(row => Of(row.Sums)).ToList();
            var known = rows.Select(row => row.Use).OfType<decimal>().ToList();
            return new Totals(
                known.Count == 0 ? null : known.Sum(), rows.Sum(row => row.UseInGaps),
                rows.Select(row => row.GapSeconds).DefaultIfEmpty().Max(), rows.Count > 0 && rows.TrueForAll(row => row.IsComplete));
        }
    }
}
