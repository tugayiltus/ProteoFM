using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Telemetry;

/// <summary>One channel in one period.</summary>
/// <param name="Number">Names it in the answer.</param>
/// <param name="ChannelId">Its samples and its kept sums are read.</param>
/// <param name="IsCounter">Whether the values count up, so that the difference of two is a use.</param>
/// <param name="Pause">The longest time between two values that is no gap.</param>
/// <param name="FromAt">The first moment.</param>
/// <param name="UntilAt">The first moment after it.</param>
internal sealed record SumPeriod(
    int Number, Guid ChannelId, bool IsCounter, TimeSpan Pause, DateTimeOffset FromAt, DateTimeOffset UntilAt);

/// <summary>From when the counter of a channel has the number of a reset, until the next one.</summary>
/// <param name="Number">The period that needs it.</param>
/// <param name="Epoch">The number of the reset.</param>
/// <param name="FromAt">When the counter started again.</param>
/// <param name="UntilAt">The next reset, or the end of the values that are read.</param>
/// <param name="StartValue">The value with which it started, in the unit of the channel.</param>
internal sealed record SumEpoch(int Number, int Epoch, DateTimeOffset FromAt, DateTimeOffset UntilAt, decimal StartValue);

/// <summary>A value that is not a sample: a reading by hand, or the value with which a counter started again.</summary>
/// <param name="Number">The period that it belongs to.</param>
/// <param name="Epoch">The number of resets before it.</param>
/// <param name="ObservedAt">When it was true.</param>
/// <param name="Value">The value in the unit of the channel.</param>
/// <param name="IsReading">Whether it is shown as a value. The start of a counter is not.</param>
internal sealed record SumPoint(int Number, int Epoch, DateTimeOffset ObservedAt, decimal Value, bool IsReading);

/// <summary>What the values of a channel say in one part of a period, before the gaps to the next part are known.</summary>
internal sealed class SlotSum
{
    public required int Number { get; init; }

    /// <summary>The part, counted from 1. 0 is the time before the period, and the one after the last is the time after it.</summary>
    public required int Slot { get; init; }

    public required int Epoch { get; init; }

    public DateTimeOffset? FirstAt { get; init; }

    public decimal? FirstValue { get; init; }

    public DateTimeOffset? LastAt { get; init; }

    public decimal? LastValue { get; init; }

    public required decimal Used { get; init; }

    public required decimal UsedInGaps { get; init; }

    public required double GapSeconds { get; init; }

    public decimal? Lowest { get; init; }

    public decimal? Highest { get; init; }

    public required decimal Total { get; init; }

    public required long Good { get; init; }

    public required long Uncertain { get; init; }

    public required long Bad { get; init; }

    public required long Lower { get; init; }
}

/// <summary>Sums samples in the database, for the answers to people and for the sums that stay when the samples go.</summary>
internal static class SampleSums
{
    /// <summary>
    /// Sums each period by the parts that begin at <paramref name="starts"/>. The last start is the end of the last part.
    /// Values up to one pause before and after a period are read too, as the parts 0 and N + 1, because a use can lie across
    /// the border. A value of a counter under an earlier one of the same epoch counts for nothing: only a reset explains it.
    /// The earlier one can lie long before the period, so one day alone gives the same use as the same day among others.
    /// </summary>
    public static Task<List<SlotSum>> SumSamplesAsync(
        this ProteoDbContext context, IReadOnlyList<SumPeriod> periods, IReadOnlyList<SumEpoch> epochs,
        IReadOnlyList<SumPoint> points, IReadOnlyList<DateTimeOffset> starts, CancellationToken cancellationToken) =>
        context.Database.SqlQuery<SlotSum>(Statement(periods, epochs, points, [.. starts])).ToListAsync(cancellationToken);

    private static FormattableString Statement(
        IReadOnlyList<SumPeriod> periods, IReadOnlyList<SumEpoch> epochs, IReadOnlyList<SumPoint> points,
        DateTimeOffset[] starts)
    {
        var numbers = periods.Select(row => row.Number).ToArray();
        var channels = periods.Select(row => row.ChannelId).ToArray();
        var counters = periods.Select(row => row.IsCounter).ToArray();
        var pauses = periods.Select(row => row.Pause.TotalSeconds).ToArray();
        var froms = periods.Select(row => row.FromAt).ToArray();
        var untils = periods.Select(row => row.UntilAt).ToArray();
        var epochNumbers = epochs.Select(row => row.Number).ToArray();
        var epochValues = epochs.Select(row => row.Epoch).ToArray();
        var epochFroms = epochs.Select(row => row.FromAt).ToArray();
        var epochUntils = epochs.Select(row => row.UntilAt).ToArray();
        var epochValuesAtStart = epochs.Select(row => row.StartValue).ToArray();
        var pointNumbers = points.Select(row => row.Number).ToArray();
        var pointEpochs = points.Select(row => row.Epoch).ToArray();
        var pointTimes = points.Select(row => row.ObservedAt).ToArray();
        var pointValues = points.Select(row => row.Value).ToArray();
        var pointReadings = points.Select(row => row.IsReading ? 1L : 0L).ToArray();
        return FormattableStringFactory.Create(
            Sql, numbers, channels, counters, pauses, froms, untils, epochNumbers, epochValues, epochFroms, epochUntils,
            pointNumbers, pointEpochs, pointTimes, pointValues, pointReadings, starts,
            epochValuesAtStart);
    }

    private const string Sql =
        """
        WITH period AS (
            SELECT * FROM unnest({0}, {1}, {2}, {3}, {4}, {5})
                AS given (number, channel_id, is_counter, pause, from_at, until_at)
        ), reset AS (
            SELECT * FROM unnest({6}, {7}, {8}, {9}, {16}) AS given (number, epoch, from_at, until_at, start_value)
        ), epoch AS (
            SELECT number, epoch, from_at, until_at, start_value FROM reset
            UNION ALL
            SELECT period.number, 0, '-infinity'::timestamptz, coalesce(min(reset.from_at), 'infinity'::timestamptz), NULL::numeric
            FROM period
            LEFT JOIN reset ON reset.number = period.number
            GROUP BY period.number
        ), past AS (
            SELECT epoch.number, epoch.epoch, greatest(
                epoch.start_value,
                (SELECT max(sample.value) FROM org.samples AS sample
                    WHERE sample.channel_id = period.channel_id AND sample.quality <> 'Bad'
                        AND sample.observed_at >= epoch.from_at
                        AND sample.observed_at < least(
                            epoch.until_at, period.from_at - make_interval(secs => period.pause))),
                (SELECT max(kept.highest) FROM org.sample_sums AS kept
                    WHERE kept.channel_id = period.channel_id AND kept.epoch = epoch.epoch
                        AND kept.start_at < period.from_at - make_interval(secs => period.pause) - interval '15 minutes')
                ) AS highest
            FROM epoch
            JOIN period ON period.number = epoch.number
            WHERE period.is_counter AND epoch.until_at > period.from_at - make_interval(secs => period.pause)
        ), piece AS (
            SELECT period.number, sample.observed_at AS moment, 1 AS rank, sample.quality <> 'Bad' AS usable,
                sample.observed_at AS first_at, sample.value AS first_value,
                sample.observed_at AS last_at, sample.value AS last_value,
                0::numeric AS used, 0::numeric AS used_in_gaps, 0::double precision AS gap_seconds,
                sample.value AS lowest, sample.value AS highest, sample.value AS total,
                (sample.quality = 'Good')::int::bigint AS good, (sample.quality = 'Uncertain')::int::bigint AS uncertain,
                (sample.quality = 'Bad')::int::bigint AS bad, 0::bigint AS lower, NULL::int AS epoch
            FROM period
            JOIN org.samples AS sample ON sample.channel_id = period.channel_id
                AND sample.observed_at >= period.from_at - make_interval(secs => period.pause)
                AND sample.observed_at < period.until_at + make_interval(secs => period.pause)
            UNION ALL
            SELECT period.number, coalesce(kept.first_at, kept.start_at), 1, kept.good + kept.uncertain > 0,
                kept.first_at, kept.first_value, kept.last_at, kept.last_value,
                kept.used, kept.used_in_gaps, kept.gap_seconds, kept.lowest, kept.highest, kept.total,
                kept.good, kept.uncertain, kept.bad, kept.lower, kept.epoch
            FROM period
            JOIN org.sample_sums AS kept ON kept.channel_id = period.channel_id
                AND kept.start_at >= period.from_at - make_interval(secs => period.pause) - interval '15 minutes'
                AND kept.start_at < period.until_at + make_interval(secs => period.pause)
            UNION ALL
            SELECT point.number, point.moment, point.is_reading::int, true, point.moment, point.value, point.moment, point.value,
                0, 0, 0, point.value, point.value, point.value, point.is_reading, 0, 0, 0, point.epoch
            FROM unnest({10}, {11}, {12}, {13}, {14}) AS point (number, epoch, moment, value, is_reading)
        ), placed AS (
            SELECT piece.*, coalesce(piece.epoch, epoch.epoch, 0) AS turn, period.pause, period.is_counter,
                CASE WHEN piece.moment < period.from_at THEN 0
                    WHEN piece.moment >= period.until_at THEN cardinality({15})
                    ELSE width_bucket(piece.moment, {15}) END AS slot
            FROM piece
            JOIN period ON period.number = piece.number
            LEFT JOIN epoch ON epoch.number = piece.number AND piece.moment >= epoch.from_at AND piece.moment < epoch.until_at
        ), judged AS (
            SELECT placed.*, usable AND (NOT is_counter OR first_value >= coalesce(
                greatest(past.highest, max(last_value) FILTER (WHERE usable) OVER (
                    PARTITION BY placed.number, turn ORDER BY moment, rank
                    ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING)),
                first_value)) AS counts
            FROM placed
            LEFT JOIN past ON past.number = placed.number AND past.epoch = placed.turn
        ), stepped AS (
            SELECT judged.*, first_value - lag(last_value) OVER pair AS more,
                extract(epoch FROM first_at - lag(last_at) OVER pair)::double precision AS seconds
            FROM judged
            WINDOW pair AS (PARTITION BY number, slot, turn, counts ORDER BY moment, rank)
        )
        SELECT number, slot, turn AS epoch,
            min(first_at) FILTER (WHERE counts) AS first_at,
            (array_agg(first_value ORDER BY moment, rank) FILTER (WHERE counts))[1] AS first_value,
            max(last_at) FILTER (WHERE counts) AS last_at,
            (array_agg(last_value ORDER BY moment DESC, rank DESC) FILTER (WHERE counts))[1] AS last_value,
            coalesce(sum(used + CASE WHEN seconds <= pause THEN more ELSE 0 END)
                FILTER (WHERE counts AND is_counter), 0) AS used,
            coalesce(sum(used_in_gaps + CASE WHEN seconds > pause THEN more ELSE 0 END)
                FILTER (WHERE counts AND is_counter), 0) AS used_in_gaps,
            coalesce(sum(gap_seconds + CASE WHEN seconds > pause THEN seconds ELSE 0 END)
                FILTER (WHERE counts), 0) AS gap_seconds,
            min(lowest) FILTER (WHERE counts) AS lowest,
            max(highest) FILTER (WHERE counts) AS highest,
            coalesce(sum(total) FILTER (WHERE counts), 0) AS total,
            coalesce(sum(good) FILTER (WHERE counts), 0)::bigint AS good,
            coalesce(sum(uncertain) FILTER (WHERE counts), 0)::bigint AS uncertain,
            sum(bad)::bigint AS bad,
            sum(lower + CASE WHEN usable AND NOT counts THEN good + uncertain ELSE 0 END)::bigint AS lower
        FROM stepped
        GROUP BY number, slot, turn
        ORDER BY number, slot, turn
        """;
}
