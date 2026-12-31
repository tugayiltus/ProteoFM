using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Meters;

namespace ProteoFM.Modules.Telemetry;

/// <summary>
/// Gives the values of the channel that counts to its meter, as readings. The rules of the meter and the limits of the
/// measurement then warn as they do for every other reading, once for each crossing. A channel brings many values, so a
/// meter gets one for each hour, and at once the one with which a rule or a limit changes its answer.
/// </summary>
public sealed class MeterFeed(
    ProteoDbContext context, MeterSettlement meters, MeasurementSettlement measurements, IEnumerable<IDeviceCheck> checks,
    TimeProvider clock)
{
    private static readonly TimeSpan Between = TimeSpan.FromHours(1);

    /// <summary>Runs in the transaction in which the samples were saved.</summary>
    /// <param name="connector">The connection that sent them.</param>
    /// <param name="channels">The channels of the samples.</param>
    /// <param name="added">The samples that are new.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    internal async Task FeedAsync(
        Connector connector, IEnumerable<KnownChannel> channels, IReadOnlyList<Sample> added,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var fresh = added.Where(row => row.Quality is not SampleQuality.Bad).ToLookup(row => row.ChannelId);

        // The order of the meters is always the same, so two batches never wait for each other.
        foreach (var place in channels.Where(row => fresh.Contains(row.Channel.Id)).OrderBy(row => row.Channel.MeterId))
        {
            // A connection that comes back brings the values of the time before too. They are history and warn nobody.
            var oldest = now - LongestDelay(place.Channel);
            var live = fresh[place.Channel.Id].Where(row => row.ObservedAt >= oldest).OrderBy(row => row.ObservedAt).ToList();
            if (live.Count > 0
                && await context.FindCountingAsync(place.Channel.MeterId, cancellationToken) == place.Channel.Id)
            {
                await FeedAsync(connector, place, live, now, cancellationToken);
            }
        }
    }

    private static TimeSpan LongestDelay(Channel channel) =>
        TimeSpan.FromSeconds(Math.Max(channel.ExpectedSeconds ?? 0, Between.TotalSeconds));

    private async Task FeedAsync(
        Connector connector, KnownChannel place, List<Sample> live, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var channel = place.Channel;
        var meter = await context.HoldAsync(context.Meters, channel.MeterId, version: null, cancellationToken);

        // Somebody can have chosen another channel while this one waited for the meter.
        if (!meter.IsActive || await context.FindCountingAsync(meter.Id, cancellationToken) != channel.Id
            || await meters.FindPlaceAsync(meter, cancellationToken) is null)
        {
            return;
        }

        var definition = await context.MeasurementDefinitions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.MeterId == meter.Id, cancellationToken);
        if (meter.Kind is MeterKind.Gauge)
        {
            live = await KeepNewestAsync(channel, live, cancellationToken);
        }

        if (definition is not null)
        {
            // An alarm tells what is true now, however seldom the channel sends.
            live.RemoveAll(row => row.ObservedAt < now - Between);
        }

        var conversion = SampleUnits.Of(channel, meter.Unit);
        var state = await ReadStateAsync(meter, definition, cancellationToken);
        foreach (var sample in live)
        {
            var value = conversion.ForMeter(sample.Value);
            if (!state.Needs(sample.ObservedAt, value))
            {
                continue;
            }

            var reading = new MeterReading
            {
                Id = Guid.CreateVersion7(),
                TenantId = meter.TenantId,
                MeterId = meter.Id,
                Kind = MeterReadingKind.Reading,
                Epoch = meter.Epoch,
                Value = value,
                ObservedAt = sample.ObservedAt,
                RecordedAt = now,
                RecordedBy = connector.CreatedBy,
                WorkOrderId = definition is null ? null : await meters.FindAskingAsync(meter.Id, cancellationToken),
                Origin = connector.SourceSystem,
                ExternalId = string.Create(
                    CultureInfo.InvariantCulture, $"{channel.Id:N}/{sample.ObservedAt.UtcTicks / TimeSpan.TicksPerMicrosecond}"),
                DeviceId = definition?.DeviceId,
                ReviewReason = definition is null
                    ? null : await checks.FindReasonAsync(definition, sample.ObservedAt, cancellationToken),
            };
            await TakeAsync(meter, definition, reading, cancellationToken);
            state = await ReadStateAsync(meter, definition, cancellationToken);
        }
    }

    /// <summary>
    /// A gauge shows a state, and an older state is over. So only its newest value is judged. A counter needs them all.
    /// </summary>
    private async Task<List<Sample>> KeepNewestAsync(
        Channel channel, List<Sample> live, CancellationToken cancellationToken)
    {
        var newest = await context.Samples
            .Where(row => row.ChannelId == channel.Id && row.Quality != SampleQuality.Bad)
            .MaxAsync(row => (DateTimeOffset?)row.ObservedAt, cancellationToken);
        return live.FindAll(row => row.ObservedAt == newest);
    }

    /// <summary>The same steps as for a reading of a person.</summary>
    private async Task TakeAsync(
        Meter meter, MeasurementDefinition? definition, MeterReading reading, CancellationToken cancellationToken)
    {
        context.Add(reading);
        var askedBy = reading.ReviewReason is null ? await meters.AnswerAsync(meter, reading, cancellationToken) : null;
        meter.Version++;
        await context.SaveChangesAsync(cancellationToken);
        if (definition is null)
        {
            await meters.SettleAsync(meter, cancellationToken);
        }
        else if (reading.ReviewReason is null)
        {
            await measurements.JudgeAsync(meter, reading, askedBy, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<FeedState> ReadStateAsync(
        Meter meter, MeasurementDefinition? definition, CancellationToken cancellationToken)
    {
        // One that waits for a planner is the last one too. Otherwise a device that nobody trusts would fill the list.
        var last = await context.MeterReadings.AsNoTracking()
            .Where(row => row.MeterId == meter.Id && !context.MeterReadings.Any(other => other.CorrectsId == row.Id))
            .LatestFirst(meter.Kind).FirstOrDefaultAsync(cancellationToken);
        if (definition is not null)
        {
            return new FeedState(meter.Kind, last)
            {
                Limits = await context.MeasurementLimits.AsNoTracking().Where(row => row.MeterId == meter.Id)
                    .OrderByDescending(row => row.ValidFrom).ThenByDescending(row => row.Number)
                    .ToListAsync(cancellationToken),
                HasAlarm = await context.MeasurementAlarms.AnyAsync(
                    row => row.MeterId == meter.Id && row.EndedAt == null, cancellationToken),
            };
        }

        var rules = await context.MeterRules.AsNoTracking().Where(row => row.MeterId == meter.Id && row.IsActive)
            .ToListAsync(cancellationToken);
        var crossings = await context.ReadCrossingsAsync(rules.ConvertAll(row => row.Id), cancellationToken);
        var use = await context.ReadUseAsync(meter.Id, cancellationToken);
        var levels = new List<(MeterRule Rule, bool IsCrossed)>();
        var targets = new List<decimal>();
        foreach (var rule in rules)
        {
            var known = crossings[rule.Id].ToList();
            if (rule.Condition is not MeterCondition.EveryUse)
            {
                levels.Add((rule, known.Exists(row => row.EndedAt is null)));
                continue;
            }

            var target = await context.ReadTargetAsync(meter, rule, use, known, cancellationToken);
            if (target is { Progress.Open: null })
            {
                targets.Add(use.ShownAt(meter.Epoch, target.Total));
            }
        }

        return new FeedState(meter.Kind, last) { Levels = levels, Targets = targets };
    }

    /// <summary>What the meter knows now, to decide which of many values it needs.</summary>
    /// <param name="Kind">Whether it counts up.</param>
    /// <param name="Last">Its latest reading, also one that waits for a planner.</param>
    private sealed record FeedState(MeterKind Kind, MeterReading? Last)
    {
        /// <summary>The rules by a level, and whether each one is crossed now.</summary>
        public IReadOnlyList<(MeterRule Rule, bool IsCrossed)> Levels { get; init; } = [];

        /// <summary>What the counter shows when the next maintenance is due.</summary>
        public IReadOnlyList<decimal> Targets { get; init; } = [];

        /// <summary>The limits of the measurement, the latest one first.</summary>
        public IReadOnlyList<MeasurementLimit> Limits { get; init; } = [];

        public bool HasAlarm { get; init; }

        public bool Needs(DateTimeOffset observedAt, decimal value)
        {
            if (Last is null)
            {
                return true;
            }

            // A counter that shows less was replaced or started again. Only a planner can say so.
            if (observedAt <= Last.ObservedAt || (Kind is MeterKind.Counter && value < Last.Value))
            {
                return false;
            }

            return observedAt - Last.ObservedAt >= Between
                || Levels.Any(row => row.Rule.Condition.IsMetBy(row.Rule.Threshold, value) != row.IsCrossed)
                || Targets.Any(target => value >= target)
                || ChangesAlarm(Last, observedAt, value);
        }

        private bool ChangesAlarm(MeterReading last, DateTimeOffset observedAt, decimal value)
        {
            if (Limits.FirstOrDefault(row => row.ValidFrom <= observedAt) is not { } limit)
            {
                return false;
            }

            var isBroken = limit.IsBrokenBy(value);
            return isBroken != limit.IsBrokenBy(last.Value) || (last.ReviewReason is null && isBroken != HasAlarm);
        }
    }
}
