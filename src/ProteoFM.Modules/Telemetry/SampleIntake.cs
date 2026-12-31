using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Telemetry;

/// <param name="Channel">The channel.</param>
/// <param name="Meter">The meter that it belongs to.</param>
internal sealed record KnownChannel(Channel Channel, ChannelMeter Meter);

/// <param name="Answer">What the sender learns.</param>
/// <param name="Added">The new samples. They are not in the context yet.</param>
internal sealed record JudgedSamples(SampleAnswer Answer, IReadOnlyList<Sample> Added);

/// <summary>
/// Decides about every sample of a batch. It only reads, so the check of a connection gives the same answer as the real
/// delivery.
/// </summary>
public sealed class SampleIntake(
    ProteoDbContext context, ChannelReader reader, IOptions<TelemetryOptions> options, TimeProvider clock)
{
    /// <summary>
    /// The channels that a system has at some sites, by their key. One key has several when its sensor went from machine to
    /// machine.
    /// </summary>
    internal async Task<ILookup<string, KnownChannel>> FindChannelsAsync(
        string sourceSystem, IReadOnlyCollection<Guid> facilityIds, NewSamples request, CancellationToken cancellationToken)
    {
        var keys = request.Samples.Select(row => row.Channel).Where(FieldChecks.CanBeStored).Distinct().ToList();
        var channels = await context.Channels.AsNoTracking()
            .Where(row => row.SourceSystem == sourceSystem && (row.IsActive || row.RemovedAt != null)
                && keys.Contains(row.Key!))
            .ToListAsync(cancellationToken);
        var meters = await reader.ReadMetersAsync(
            [.. channels.Select(row => row.MeterId).Distinct()], cancellationToken);
        return channels.Select(row => new KnownChannel(row, meters[row.MeterId].Meter))
            .Where(row => facilityIds.Contains(row.Meter.FacilityId))
            .ToLookup(row => row.Channel.Key!, StringComparer.Ordinal);
    }

    internal async Task<JudgedSamples> JudgeAsync(
        ILookup<string, KnownChannel> channels, NewSamples request, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var times = request.Samples.Select(row => Cut(row.ObservedAt)).ToList();
        var known = await ReadKnownAsync(channels, [.. times.Distinct()], cancellationToken);
        var results = new List<SampleResult>(request.Samples.Count);
        var added = new List<Sample>();
        foreach (var (index, row) in request.Samples.Index())
        {
            var observedAt = times[index];

            // The machine at which the sensor was at the time of the sample, not the one of today.
            var place = channels[row.Channel].FirstOrDefault(known => known.Channel.TakesAt(observedAt));
            var refusal = FindRefusal(place, row, observedAt, now);
            if (place is null || refusal is not null)
            {
                results.Add(new SampleResult(
                    index, row.Channel, observedAt, SampleOutcome.Refused, refusal, MeterValue: null, MeterUnit: null));
                continue;
            }

            var outcome = SampleOutcome.Stored;
            var key = (place.Channel.Id, observedAt);
            if (known.TryGetValue(key, out var before))
            {
                outcome = before == (row.Value, row.Quality) ? SampleOutcome.Repeated : SampleOutcome.Conflict;
            }
            else
            {
                known.Add(key, (row.Value, row.Quality));
                added.Add(new Sample
                {
                    TenantId = place.Channel.TenantId,
                    ChannelId = place.Channel.Id,
                    ObservedAt = observedAt,
                    Value = row.Value,
                    Quality = row.Quality,
                    ReceivedAt = now,
                });
            }

            var unit = place.Meter.Unit;
            results.Add(new SampleResult(
                index, row.Channel, observedAt, outcome, Reason: null,
                SampleUnits.Of(place.Channel, unit).ForMeter(row.Value), unit));
        }

        return new JudgedSamples(
            new SampleAnswer(
                CountOf(results, SampleOutcome.Stored), CountOf(results, SampleOutcome.Repeated),
                CountOf(results, SampleOutcome.Conflict), CountOf(results, SampleOutcome.Refused), results),
            added);
    }

    private static int CountOf(List<SampleResult> results, SampleOutcome outcome) =>
        results.Count(row => row.Outcome == outcome);

    /// <summary>The database keeps microseconds, so two times that differ by less are the same sample.</summary>
    private static DateTimeOffset Cut(DateTimeOffset time) =>
        new(time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);

    private SampleRefusal? FindRefusal(KnownChannel? place, NewSample row, DateTimeOffset observedAt, DateTimeOffset now)
    {
        if (place is null)
        {
            return SampleRefusal.UnknownChannel;
        }

        if (!string.Equals(row.Unit, place.Channel.Unit, StringComparison.Ordinal))
        {
            return SampleRefusal.WrongUnit;
        }

        if (!SampleValues.CanBeStored(row.Value) || (place.Meter.Kind is MeterKind.Counter && row.Value < 0)
            || !MeterValues.CanBeStored(SampleUnits.Of(place.Channel, place.Meter.Unit).ForMeter(row.Value)))
        {
            return SampleRefusal.OutOfRange;
        }

        return observedAt > now ? SampleRefusal.Future
            : observedAt < now.AddDays(-options.Value.OldestSampleDays) ? SampleRefusal.TooOld : null;
    }

    private async Task<Dictionary<(Guid Channel, DateTimeOffset At), (decimal Value, SampleQuality Quality)>> ReadKnownAsync(
        ILookup<string, KnownChannel> channels, List<DateTimeOffset> times, CancellationToken cancellationToken)
    {
        var ids = channels.SelectMany(rows => rows).Select(row => row.Channel.Id).ToList();
        return await context.Samples.AsNoTracking()
            .Where(row => ids.Contains(row.ChannelId) && times.Contains(row.ObservedAt))
            .ToDictionaryAsync(
                row => (row.ChannelId, row.ObservedAt), row => (row.Value, row.Quality), cancellationToken);
    }
}
