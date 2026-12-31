using System.Text.Json.Serialization;
using ProteoFM.Modules.Measurements;

namespace ProteoFM.Modules.Reliability;

/// <summary>What the values of a channel were in one hour, in the unit of its meter. Empty when none counts.</summary>
public readonly record struct PilotHour(double? Mean, double? Low, double? High)
{
    [JsonIgnore]
    public bool HasValues => Mean is not null;
}

/// <summary>A time in which the machine did not work as usual: a downtime and the repair that belongs to it.</summary>
/// <param name="IsFailure">False for planned maintenance.</param>
/// <param name="StartedAt">When it began.</param>
/// <param name="NormalFrom">When the machine worked as usual again. Empty while it does not.</param>
public sealed record PilotStop(bool IsFailure, DateTimeOffset StartedAt, DateTimeOffset? NormalFrom);

/// <summary>A version of the fixed limit. It counts until the next one.</summary>
public sealed record PilotLimit(DateTimeOffset ValidFrom, LimitOperator Operator, decimal? Lower, decimal? Upper)
{
    internal bool IsBrokenBy(decimal value) => MeasurementLimit.IsBroken(Operator, Lower, Upper, value);
}

/// <summary>Everything that a run reads. The same inputs always give the same result.</summary>
/// <param name="From">The first day in UTC.</param>
/// <param name="Until">The day after the last one.</param>
/// <param name="Hours">One entry for each hour of the period.</param>
/// <param name="Stops">The stops of the machine that touch the period.</param>
/// <param name="Limits">The versions of the fixed limit. Empty when the channel has none.</param>
public sealed record PilotInputs(
    DateOnly From, DateOnly Until, IReadOnlyList<PilotHour> Hours, IReadOnlyList<PilotStop> Stops,
    IReadOnlyList<PilotLimit> Limits);

/// <summary>What a run needs and the history does not have.</summary>
public enum PilotNeed
{
    /// <summary>Failures before the test part, with enough values in the day before them.</summary>
    LearningFailures,

    /// <summary>Failures in the test part, with enough values before them.</summary>
    TestFailures,

    /// <summary>Days before the test part in which the machine worked as usual.</summary>
    NormalPeriods,

    /// <summary>The share of the hours with values, in percent, in the part that has fewer.</summary>
    Coverage,
}

/// <param name="Need">What is missing.</param>
/// <param name="Found">How much there is.</param>
/// <param name="Needed">How much a result needs at least.</param>
public sealed record PilotShortage(PilotNeed Need, double Found, double Needed);

/// <summary>Why there are no numbers.</summary>
public enum PilotReason
{
    /// <summary>The history is too short. The shortages name what is missing.</summary>
    ShortHistory,

    /// <summary>Before the failures the values were as on normal days, so this channel tells nothing about them.</summary>
    NoDifference,

    /// <summary>The channel had no fixed limit in the test part.</summary>
    NoLimit,
}

/// <summary>A time without values while the machine worked as usual.</summary>
public sealed record PilotGap(DateTimeOffset StartAt, DateTimeOffset EndAt);

/// <summary>What is known about the signal of the channel.</summary>
/// <param name="CoveragePercent">The share of the hours with values in the whole period.</param>
/// <param name="TestCoveragePercent">The same in the test part.</param>
/// <param name="HoursWithoutValues">How many hours of the period have none.</param>
/// <param name="Gaps">How many times without values there are.</param>
/// <param name="LongestGaps">The longest of them, the longest first.</param>
public sealed record PilotSignal(
    double CoveragePercent, double TestCoveragePercent, int HoursWithoutValues, int Gaps,
    IReadOnlyList<PilotGap> LongestGaps);

/// <summary>What the learning part said. It is a comparison of values, not a chance of a failure.</summary>
/// <param name="NormalMean">The mean of the normal days.</param>
/// <param name="NormalDeviation">How far normal days lie from it.</param>
/// <param name="BeforeFailureMean">The middle one of the days before a failure.</param>
/// <param name="WarningLine">Halfway between the two. A day beyond it is a warning.</param>
public sealed record PilotPattern(double NormalMean, double NormalDeviation, double BeforeFailureMean, double WarningLine);

/// <summary>How well one rule would have warned in the test part.</summary>
/// <param name="Failures">The failures that the rule could have seen: found and missed.</param>
/// <param name="Found">Those with a warning in the days before.</param>
/// <param name="Missed">Those without one.</param>
/// <param name="Unseen">Failures without enough values before them. Nobody can say whether they would have been found.</param>
/// <param name="FalseAlarms">Warnings without a failure in the days after.</param>
/// <param name="FalseAlarmsPer30Days">The same for each 30 days in which the rule could warn.</param>
/// <param name="Undecided">Warnings so close to the end of the period that nobody knows.</param>
/// <param name="ShortestLeadHours">The shortest time from a warning to its failure. Empty when none was found.</param>
/// <param name="MedianLeadHours">The middle one of these times.</param>
/// <param name="EvaluatedHours">In how many hours the rule could warn.</param>
public sealed record PilotScore(
    int Failures, int Found, int Missed, int Unseen, int FalseAlarms, double FalseAlarmsPer30Days, int Undecided,
    double? ShortestLeadHours, double? MedianLeadHours, int EvaluatedHours);

/// <param name="SplitAt">The learning part ends and the test part begins here.</param>
/// <param name="LearningFailures">The failures from which the method learned.</param>
/// <param name="TestFailures">The failures in the test part.</param>
/// <param name="NormalPeriods">The normal days from which the method learned.</param>
/// <param name="Confidence">How many failures the result rests on, by the rule of the risks.</param>
/// <param name="Shortages">What is missing. With one of them no rule has a number.</param>
/// <param name="Signal">How complete the values are.</param>
/// <param name="Pattern">What was learned. Empty without a result of the model.</param>
/// <param name="Model">The result of the comparison with the machine's own past.</param>
/// <param name="ModelReason">Why it has none.</param>
/// <param name="Limit">The result of the fixed limit, on the same test part. It never counts for the model.</param>
/// <param name="LimitReason">Why it has none.</param>
public sealed record PilotResult(
    DateTimeOffset SplitAt, int LearningFailures, int TestFailures, int NormalPeriods, RiskConfidence Confidence,
    IReadOnlyList<PilotShortage> Shortages, PilotSignal Signal, PilotPattern? Pattern, PilotScore? Model,
    PilotReason? ModelReason, PilotScore? Limit, PilotReason? LimitReason);

/// <summary>
/// Compares the day before each failure with the normal days of the same machine, and then tries on a later part of the
/// period how well that would have warned. The fixed limit is tried on the same part and judged apart. It is a plain
/// calculation on the given inputs (ADR-0087).
/// </summary>
public static class PilotMethod
{
    public const string Name = "day_before_failure_against_normal_days";
    public const int Version = 1;

    /// <summary>The hours before a failure that are compared, and the length of a normal period.</summary>
    public const int WindowHours = 24;

    /// <summary>A window with fewer hours that have values is unknown, never normal.</summary>
    public const int LeastWindowHours = 12;

    /// <summary>A warning is right when a failure follows within these days. Until then it is one warning.</summary>
    public const int HorizonDays = 7;

    public const int LeastLearningFailures = 3;
    public const int LeastTestFailures = 2;
    public const int LeastNormalPeriods = 14;
    public const double LeastCoveragePercent = 50;
    public const int MostGaps = 20;

    /// <summary>The learning part is two of three days, and always the earlier ones.</summary>
    private const int LearningShare = 2;
    private const int AllShares = 3;

    /// <summary>The days before failures have to lie this many deviations from the normal ones, or nothing is learned.</summary>
    private const double LeastDistance = 4;

    /// <summary>The smallest deviation, as a share of the mean. Noise of a steady sensor is no sign.</summary>
    private const double LeastDeviationShare = 0.01;

    private const int HoursOfADay = 24;
    private const int HorizonHours = HorizonDays * HoursOfADay;
    private const double HoursOf30Days = 30 * HoursOfADay;
    private const int Decimals = 4;

    /// <summary>The first day of the test part.</summary>
    public static DateOnly SplitOf(DateOnly from, DateOnly until) =>
        from.AddDays((until.DayNumber - from.DayNumber) * LearningShare / AllShares);

    public static PilotResult Judge(PilotInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var period = Period.Of(inputs);
        var before = period.Failures.Where(row => row.Hour < period.Split).ToList();
        var after = period.Failures.Where(row => row.Hour >= period.Split).ToList();

        // Only values from before the test part, and only failures that are known there, may teach something.
        var warnings = before.Select(row => period.MeanBefore(row.Hour, 0)).OfType<double>().ToList();
        var normals = NormalMeans(period, before);
        var seen = after.Count(row => CanSee(period, row, hour => period.MeanBefore(hour, period.Split) is not null));
        var signal = SignalOf(period);
        List<PilotShortage> shortages =
        [
            .. new PilotShortage[]
            {
                new(PilotNeed.LearningFailures, warnings.Count, LeastLearningFailures),
                new(PilotNeed.TestFailures, seen, LeastTestFailures),
                new(PilotNeed.NormalPeriods, normals.Count, LeastNormalPeriods),
                new(PilotNeed.Coverage, Math.Min(signal.CoveragePercent, signal.TestCoveragePercent), LeastCoveragePercent),
            }.Where(row => row.Found < row.Needed),
        ];
        var pattern = shortages.Count > 0 ? null : Learn(normals, warnings);
        var limit = shortages.Count > 0 ? null : ScoreOf(period, after, hour => BreaksLimit(period, hour));
        return new(
            period.TimeOf(period.Split), warnings.Count, after.Count, normals.Count,
            shortages.Count > 0 ? RiskConfidence.Insufficient : RiskMethod.OfFailures(warnings.Count + seen).Confidence,
            shortages, signal, pattern,
            pattern is null ? null : ScoreOf(period, after, hour => IsBeyond(period, pattern, hour)),
            shortages.Count > 0 ? PilotReason.ShortHistory : pattern is null ? PilotReason.NoDifference : null,
            limit is { EvaluatedHours: > 0 } ? limit : null,
            shortages.Count > 0 ? PilotReason.ShortHistory
                : limit is { EvaluatedHours: > 0 } ? null : PilotReason.NoLimit);
    }

    /// <summary>The means of the whole normal days of the learning part, away from every stop and from the days before a failure.</summary>
    private static List<double> NormalMeans(Period period, List<Failure> failures)
    {
        var means = new List<double>();
        for (var start = 0; start + WindowHours <= period.Split; start += WindowHours)
        {
            var end = start + WindowHours;
            var isNearFailure = failures.Exists(row => row.Hour >= start && start + WindowHours > row.Hour - HorizonHours);
            if (!isNearFailure && !Enumerable.Range(start, WindowHours).Any(hour => period.IsStopped[hour])
                && period.MeanBefore(end, start) is { } mean)
            {
                means.Add(mean);
            }
        }

        return means;
    }

    private static PilotPattern? Learn(List<double> normals, List<double> warnings)
    {
        var mean = normals.Average();
        var deviation = Math.Max(
            Math.Sqrt(normals.Average(value => (value - mean) * (value - mean))), Math.Abs(mean) * LeastDeviationShare);
        var warning = MedianOf(warnings);
        var distance = Math.Abs(warning - mean);
        return distance <= 0 || distance < deviation * LeastDistance
            ? null
            : new(Rounded(mean), Rounded(deviation), Rounded(warning), Rounded((mean + warning) / 2));
    }

    /// <summary>Null when the day before the hour has too few values.</summary>
    private static bool? IsBeyond(Period period, PilotPattern pattern, int hour) =>
        period.MeanBefore(hour, period.Split) is not { } mean ? null
            : pattern.WarningLine > pattern.NormalMean ? mean > pattern.WarningLine : mean < pattern.WarningLine;

    /// <summary>Null when the last hour has no value or had no limit.</summary>
    private static bool? BreaksLimit(Period period, int hour)
    {
        var values = period.Hours[hour - 1];
        return period.IsStopped[hour - 1] || values is not { Low: { } low, High: { } high }
            || period.LimitAt(hour - 1) is not { } limit
            ? null
            : limit.IsBrokenBy((decimal)low) || limit.IsBrokenBy((decimal)high);
    }

    private static bool CanSee(Period period, Failure failure, Func<int, bool> isKnown) =>
        Enumerable.Range(failure.Hour - HorizonHours + 1, HorizonHours)
            .Any(hour => hour > period.Split && !period.IsStopped[hour - 1] && IsBefore(period, hour, failure) && isKnown(hour));

    /// <summary>
    /// Goes through the test part hour by hour, as a rule would have lived through it. At each full hour the rule sees only
    /// what was over then.
    /// </summary>
    /// <param name="period">The period.</param>
    /// <param name="failures">The failures of the test part.</param>
    /// <param name="warns">Whether the rule warns at the beginning of an hour. Null when it cannot say.</param>
    private static PilotScore ScoreOf(Period period, List<Failure> failures, Func<int, bool?> warns)
    {
        var warnings = new List<int>();
        var evaluated = 0;
        var quietUntil = 0;
        for (var hour = period.Split + 1; hour <= period.Hours.Count; hour++)
        {
            if (period.IsStopped[hour - 1])
            {
                quietUntil = 0;
                continue;
            }

            // A warning at the moment of the failure warns nobody.
            if (warns(hour) is not { } isWarning || failures.Exists(row => row.At == period.TimeOf(hour)))
            {
                continue;
            }

            evaluated++;
            if (isWarning && hour >= quietUntil)
            {
                warnings.Add(hour);
                quietUntil = hour + HorizonHours;
            }
        }

        var leads = new List<double>();
        var missed = 0;
        var unseen = 0;
        foreach (var failure in failures)
        {
            var first = warnings.Cast<int?>().FirstOrDefault(hour => IsBefore(period, hour!.Value, failure));
            if (first is { } warning)
            {
                leads.Add((failure.At - period.TimeOf(warning)).TotalHours);
            }
            else if (CanSee(period, failure, hour => warns(hour) is not null))
            {
                missed++;
            }
            else
            {
                unseen++;
            }
        }

        var open = warnings.Where(hour => !failures.Exists(row => IsBefore(period, hour, row))).ToList();
        var undecided = open.Count(hour => hour + HorizonHours > period.Hours.Count);
        var falseAlarms = open.Count - undecided;
        return new(
            leads.Count + missed, leads.Count, missed, unseen, falseAlarms,
            evaluated == 0 ? 0 : Rounded(falseAlarms * HoursOf30Days / evaluated), undecided,
            leads.Count == 0 ? null : Rounded(leads.Min()), leads.Count == 0 ? null : Rounded(MedianOf(leads)), evaluated);
    }

    private static bool IsBefore(Period period, int warning, Failure failure) =>
        failure.At - period.TimeOf(warning) is var lead && lead > TimeSpan.Zero && lead <= TimeSpan.FromDays(HorizonDays);

    private static PilotSignal SignalOf(Period period)
    {
        var gaps = new List<(int Start, int End)>();
        for (var hour = 0; hour < period.Hours.Count; hour++)
        {
            if (period.IsStopped[hour] || period.Hours[hour].HasValues)
            {
                continue;
            }

            if (gaps.Count > 0 && gaps[^1].End == hour)
            {
                gaps[^1] = (gaps[^1].Start, hour + 1);
            }
            else
            {
                gaps.Add((hour, hour + 1));
            }
        }

        return new(
            CoverageOf(period, 0), CoverageOf(period, period.Split), gaps.Sum(row => row.End - row.Start), gaps.Count,
            [
                .. gaps.OrderByDescending(row => row.End - row.Start).ThenBy(row => row.Start).Take(MostGaps)
                    .Select(row => new PilotGap(period.TimeOf(row.Start), period.TimeOf(row.End))),
            ]);
    }

    /// <summary>The hours of a stop do not count: a machine that stands still may send nothing.</summary>
    private static double CoverageOf(Period period, int start)
    {
        var working = Enumerable.Range(start, period.Hours.Count - start).Where(hour => !period.IsStopped[hour]).ToList();
        return working.Count == 0
            ? 0
            : Rounded(100.0 * working.Count(hour => period.Hours[hour].HasValues) / working.Count);
    }

    private static double MedianOf(List<double> values)
    {
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    private static double Rounded(double value) => Math.Round(value, Decimals, MidpointRounding.AwayFromZero);

    /// <param name="At">When it began.</param>
    /// <param name="Hour">The hour in which it began. No value of this hour belongs to the time before.</param>
    private sealed record Failure(DateTimeOffset At, int Hour);

    /// <summary>The period as hours, with the hours that belong to a stop or its repair.</summary>
    private sealed record Period(
        DateTimeOffset Start, IReadOnlyList<PilotHour> Hours, int Split, bool[] IsStopped, IReadOnlyList<Failure> Failures,
        IReadOnlyList<PilotLimit> Limits)
    {
        public static Period Of(PilotInputs inputs)
        {
            var start = new DateTimeOffset(inputs.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var count = (inputs.Until.DayNumber - inputs.From.DayNumber) * HoursOfADay;
            if (inputs.Hours.Count != count)
            {
                throw new ArgumentException("There has to be one entry for each hour of the period.", nameof(inputs));
            }

            var stopped = new bool[count];
            var failures = new List<Failure>();
            foreach (var stop in inputs.Stops.OrderBy(row => row.StartedAt))
            {
                var first = (int)Math.Floor((stop.StartedAt - start).TotalHours);
                var last = stop.NormalFrom is { } end ? (int)Math.Ceiling((end - start).TotalHours) : count;

                // One that begins during another stop or its repair is the same event.
                if (stop.IsFailure && first >= 0 && first < count && !stopped[first])
                {
                    failures.Add(new(stop.StartedAt, first));
                }

                for (var hour = Math.Max(first, 0); hour < Math.Min(Math.Max(last, first + 1), count); hour++)
                {
                    stopped[hour] = true;
                }
            }

            var split = (SplitOf(inputs.From, inputs.Until).DayNumber - inputs.From.DayNumber) * HoursOfADay;
            return new(
                start, inputs.Hours, split, stopped, failures, [.. inputs.Limits.OrderBy(row => row.ValidFrom)]);
        }

        public DateTimeOffset TimeOf(int hour) => Start.AddHours(hour);

        public PilotLimit? LimitAt(int hour) => Limits.LastOrDefault(row => row.ValidFrom <= TimeOf(hour));

        /// <summary>
        /// The mean of the day before the beginning of an hour. It reaches back to the last stop or to the first allowed
        /// hour. Null when too few of its hours have values.
        /// </summary>
        public double? MeanBefore(int hour, int first)
        {
            var values = new List<double>(WindowHours);
            for (var back = hour - 1; back >= Math.Max(first, hour - WindowHours) && !IsStopped[back]; back--)
            {
                if (Hours[back].Mean is { } mean)
                {
                    values.Add(mean);
                }
            }

            return values.Count < LeastWindowHours ? null : values.Average();
        }
    }
}
