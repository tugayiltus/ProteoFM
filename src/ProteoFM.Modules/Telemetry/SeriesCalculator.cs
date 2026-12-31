using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;

namespace ProteoFM.Modules.Telemetry;

/// <summary>A channel and the time in which its values are used.</summary>
/// <param name="Channel">The channel.</param>
/// <param name="Meter">Its meter.</param>
/// <param name="IntervalDays">The days between two readings of the meter by hand.</param>
/// <param name="FromAt">The first moment.</param>
/// <param name="UntilAt">The first moment after it.</param>
/// <param name="OffUntil">The channel was chosen until this moment. From the end of the span until then it was off.</param>
internal sealed record ChannelSpan(
    Channel Channel, ChannelMeter Meter, int IntervalDays, DateTimeOffset FromAt, DateTimeOffset UntilAt,
    DateTimeOffset OffUntil)
{
    /// <summary>A channel that was turned off or removed is no gap from then on, because nobody expects a value.</summary>
    public static ChannelSpan Of(
        Channel channel, ChannelMeter meter, int intervalDays, DateTimeOffset from, DateTimeOffset until)
    {
        var end = channel.EndsAt is { } off && off < until ? off : until;
        return new ChannelSpan(channel, meter, intervalDays, from, end < from ? from : end, until);
    }

    public TimeSpan Pause => Channel.LongestPause(IntervalDays);

    public bool IsCounter => Meter.Kind is MeterKind.Counter;

    /// <summary>People read the meter in its own unit.</summary>
    public string Unit => Channel.Source is ChannelSource.Manual ? Meter.Unit : Channel.Unit;
}

/// <summary>
/// Sums the values of channels by hours or days. The time between two values belongs to the parts that it lies in. Is it
/// longer than the pause of the channel, then it is a gap: its use is told apart and never put into a part (ADR-0079).
/// </summary>
public sealed class SeriesCalculator(ProteoDbContext context, TimeProvider clock)
{
    /// <param name="spans">The channels, each with its own time.</param>
    /// <param name="starts">The beginnings of the parts, and at last the end of the last one.</param>
    /// <param name="unit">The unit of the answer.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The parts of each span.</returns>
    internal async Task<IReadOnlyList<SeriesSum[]>> SumAsync(
        IReadOnlyList<ChannelSpan> spans, IReadOnlyList<DateTimeOffset> starts, string unit,
        CancellationToken cancellationToken)
    {
        var points = new List<SumPoint>();
        var epochs = new List<SumEpoch>();
        await AddReadingsAsync(spans, points, cancellationToken);
        await AddResetsAsync(spans, points, epochs, cancellationToken);
        var periods = spans.Select((span, number) => new SumPeriod(
            number, span.Channel.Id, span.IsCounter, span.Pause, span.FromAt, span.UntilAt)).ToList();
        var slots = (await context.SumSamplesAsync(periods, epochs, points, starts, cancellationToken))
            .ToLookup(row => row.Number);
        var now = clock.GetUtcNow();
        return [.. spans.Select((span, number) =>
        {
            var conversion = SampleUnits.Find(span.Channel.Quantity, span.Unit, unit)
                ?? throw new InvalidOperationException($"{span.Unit} cannot be converted to {unit}.");
            return new Joined(span, conversion, starts, now).Join(slots[number]);
        })];
    }

    /// <summary>The readings by hand are values of the channel for them.</summary>
    private async Task AddReadingsAsync(
        IReadOnlyList<ChannelSpan> spans, List<SumPoint> points, CancellationToken cancellationToken)
    {
        for (var number = 0; number < spans.Count; number++)
        {
            var span = spans[number];
            if (span.Channel.Source is not ChannelSource.Manual)
            {
                continue;
            }

            var (first, end) = (span.FromAt - span.Pause, span.UntilAt + span.Pause);
            var readings = await context.CountingReadings(span.Meter.Id)
                .Where(row => row.Kind == MeterReadingKind.Reading && row.Origin == null
                    && row.ObservedAt >= first && row.ObservedAt < end)
                .Select(row => new { row.Epoch, row.ObservedAt, row.Value }).ToListAsync(cancellationToken);
            points.AddRange(readings.Select(row => new SumPoint(number, row.Epoch, row.ObservedAt, row.Value, true)));
        }
    }

    /// <summary>A counter that starts again goes on from the value of its reset, as in the rules of the meters.</summary>
    private async Task AddResetsAsync(
        IReadOnlyList<ChannelSpan> spans, List<SumPoint> points, List<SumEpoch> epochs, CancellationToken cancellationToken)
    {
        var meterIds = spans.Where(row => row.IsCounter).Select(row => row.Meter.Id).Distinct().ToList();
        var resets = (await context.ReadResetsAsync(meterIds, cancellationToken)).ToLookup(row => row.MeterId);
        for (var number = 0; number < spans.Count; number++)
        {
            var span = spans[number];
            var (first, end) = (span.FromAt - span.Pause, span.UntilAt + span.Pause);
            var conversion = SampleUnits.Find(span.Channel.Quantity, span.Meter.Unit, span.Unit) ?? Conversion.None;
            var turns = resets[span.Meter.Id].ToEpochs(number, end, conversion).ToList();
            epochs.AddRange(turns);
            points.AddRange(turns.Where(row => row.FromAt >= first && row.FromAt < end)
                .Select(row => new SumPoint(number, row.Epoch, row.FromAt, row.StartValue, false)));
        }
    }

    /// <summary>Joins the parts of one span: what lies between the last value of one and the first value of the next.</summary>
    private sealed class Joined(
        ChannelSpan span, Conversion conversion, IReadOnlyList<DateTimeOffset> starts, DateTimeOffset now)
    {
        private readonly SeriesSum[] _parts =
            [.. Enumerable.Range(0, starts.Count - 1).Select(_ => new SeriesSum())];

        public SeriesSum[] Join(IEnumerable<SlotSum> rows)
        {
            SlotSum? before = null;
            foreach (var row in rows)
            {
                if (row.Slot > 0 && row.Slot <= _parts.Length)
                {
                    _parts[row.Slot - 1].Add(row, conversion);
                }

                if (row.FirstAt is not { } first)
                {
                    continue;
                }

                if (before is null)
                {
                    AddGap(span.FromAt, first);
                }
                else
                {
                    AddStep(before, row);
                }

                before = row;
            }

            for (var index = 0; index < _parts.Length; index++)
            {
                _parts[index].IsPartlyOff = span.UntilAt < starts[index + 1] && starts[index] < span.OffUntil
                    && span.UntilAt < span.OffUntil;
            }

            // The time since the last value is a gap only when the next one should be here already.
            var latest = Earlier(now, span.UntilAt + span.Pause);
            if (before?.LastAt is not { } last)
            {
                AddGap(span.FromAt, now);
            }
            else if (latest - last > span.Pause)
            {
                AddGap(last, now);
            }

            return _parts;
        }

        private static DateTimeOffset Earlier(DateTimeOffset one, DateTimeOffset other) => one < other ? one : other;

        private static DateTimeOffset Later(DateTimeOffset one, DateTimeOffset other) => one > other ? one : other;

        private void AddStep(SlotSum before, SlotSum after)
        {
            var (from, until) = (before.LastAt!.Value, after.FirstAt!.Value);

            // The first value after a reset is the one with which the counter started again.
            var use = span.IsCounter && before.Epoch == after.Epoch
                ? (after.FirstValue!.Value - before.LastValue!.Value) * conversion.Factor : 0;
            var seconds = (until - from).TotalSeconds;
            if (until - from > span.Pause)
            {
                AddGap(from, until);
                if (from >= span.FromAt && until < span.UntilAt)
                {
                    _parts[after.Slot - 1].AddUseInGap(use);
                }

                return;
            }

            foreach (var (part, start, end, isWhole) in Overlaps(from, until))
            {
                var share = (end - start).TotalSeconds;
                part.AddKnown(share, use * (decimal)(share / seconds), isWhole);
            }
        }

        private void AddGap(DateTimeOffset from, DateTimeOffset until)
        {
            foreach (var (part, start, end, _) in Overlaps(from, until))
            {
                part.AddGap((end - start).TotalSeconds);
            }
        }

        /// <returns>The parts that the time touches. One is whole when the time reaches past it.</returns>
        private IEnumerable<(SeriesSum Part, DateTimeOffset Start, DateTimeOffset End, bool IsWhole)> Overlaps(
            DateTimeOffset from, DateTimeOffset until)
        {
            from = Later(from, span.FromAt);
            until = Earlier(until, span.UntilAt);
            for (var index = 0; index < _parts.Length; index++)
            {
                var (start, end) = (Later(from, starts[index]), Earlier(until, starts[index + 1]));
                if (start < end)
                {
                    var isLonger = from < starts[index] || until > starts[index + 1];
                    yield return (
                        _parts[index], start, end,
                        isLonger && start == starts[index] && end == starts[index + 1]);
                }
            }
        }
    }
}
