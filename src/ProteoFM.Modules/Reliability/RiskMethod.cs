namespace ProteoFM.Modules.Reliability;

/// <param name="ChannelId">The sensor.</param>
/// <param name="Unit">The unit of its values.</param>
/// <param name="Hours">The mean of each hour that has a value. An hour without one is missing here.</param>
public sealed record SensorHours(Guid ChannelId, string Unit, IReadOnlyList<HourMean> Hours);

/// <param name="HourAt">The start of the hour.</param>
public sealed record HourMean(DateTimeOffset HourAt, double Mean);

/// <param name="At">When the failure began.</param>
/// <param name="Source">The unplanned downtime or the repair.</param>
public sealed record Failure(DateTimeOffset At, RiskSource Source);

/// <summary>What was known about an asset at one moment.</summary>
/// <param name="KnownSince">The first record of the asset, or null when there is none.</param>
public sealed record AssetPast(
    IReadOnlyList<SensorHours> Sensors, IReadOnlyList<Failure> Failures, DateTimeOffset? KnownSince);

/// <param name="IsSign">Whether the asset needs attention. Never true without enough data.</param>
public sealed record RiskAssessment(
    RiskKind Kind, bool IsSign, RiskConfidence Confidence, RiskReason Reason, List<RiskFactor> Factors,
    List<RiskSource> Sources)
{
    public bool CountsWork => Sources.Any(row => row.Kind is RiskSourceKind.WorkOrder);

    public RiskAction Action => Kind is RiskKind.ChannelAnomaly ? RiskAction.InspectAsset : RiskAction.ReviewMaintenance;
}

/// <summary>
/// The written method behind the risks of an asset (ADR-0084). It only counts and compares, so its factors explain each
/// result. Change <see cref="Version"/> with every change of a number or a rule here.
/// </summary>
public static class RiskMethod
{
    public const string Name = "comparison_with_own_past";
    public const int Version = 1;

    /// <summary>The time before the last day that tells what is usual for a sensor.</summary>
    public const int UsualDays = 28;
    public const int RecentHours = 24;
    public const int RecentDays = 90;
    public const int EarlierDays = 270;
    public const int MinimumFailures = 3;

    private const int HoursOfDay = 24;
    private const int UsualHours = UsualDays * HoursOfDay;
    private const int MinimumUsualHours = UsualHours / 2;
    private const int MinimumRecentHours = RecentHours / 2;
    private const int MinimumEarlierDays = 90;

    /// <summary>A mean is far from the usual one from this many standard deviations on.</summary>
    private const double FarDeviations = 3;

    /// <summary>The smallest difference that counts, as a share of the usual mean. Noise of a steady sensor is no sign.</summary>
    private const double SmallestShare = 0.01;
    private const double GrowthOfFailures = 2;

    private const double FairCoverage = 0.75;
    private const double FullCoverage = 0.95;
    private const int FairFailures = 6;
    private const int ManyFailures = 10;
    private const int Decimals = 3;

    public static int HorizonDaysOf(RiskKind kind) => kind is RiskKind.ChannelAnomaly ? 7 : 30;

    public static RiskAssessment Assess(RiskKind kind, AssetPast past, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(past);
        return kind is RiskKind.ChannelAnomaly ? AssessSensors(past.Sensors, at) : AssessFailures(past, at);
    }

    /// <summary>The start of the hour, because only whole hours are compared.</summary>
    public static DateTimeOffset HourOf(DateTimeOffset at)
    {
        var time = at.ToUniversalTime();
        return new DateTimeOffset(time.Year, time.Month, time.Day, time.Hour, 0, 0, TimeSpan.Zero);
    }

    private static RiskAssessment AssessSensors(IReadOnlyList<SensorHours> sensors, DateTimeOffset at)
    {
        if (sensors.Count == 0)
        {
            return new(RiskKind.ChannelAnomaly, false, RiskConfidence.Insufficient, RiskReason.NoSensor, [], []);
        }

        var until = HourOf(at);
        var from = until.AddHours(-RecentHours);
        var results = sensors.Select(sensor => Compare(sensor, from, until)).ToList();
        var signs = results.Where(row => row.IsSign).ToList();
        var gaps = results.Select(row => row.Gap).OfType<RiskFactor>();
        if (signs.Count > 0)
        {
            var (confidence, reason) = Of(signs.Min(row => row.Coverage), FairCoverage, FullCoverage);
            return new(
                RiskKind.ChannelAnomaly, true, confidence, reason, [.. signs.Select(row => row.Mean!), .. gaps],
                [.. signs.Select(row => new RiskSource(RiskSourceKind.Channel, row.ChannelId))]);
        }

        List<RiskFactor> factors = [.. results.Select(row => row.Mean).OfType<RiskFactor>(), .. gaps];
        if (results.Any(row => row.Mean is null))
        {
            return new(
                RiskKind.ChannelAnomaly, false, RiskConfidence.Insufficient, RiskReason.SensorGap, factors, []);
        }

        var (sure, why) = Of(results.Min(row => row.Coverage), FairCoverage, FullCoverage);
        return new(RiskKind.ChannelAnomaly, false, sure, why, factors, []);
    }

    private static SensorResult Compare(SensorHours sensor, DateTimeOffset from, DateTimeOffset until)
    {
        var recent = sensor.Hours.Where(row => row.HourAt >= from && row.HourAt < until).ToList();
        var usual = sensor.Hours.Where(row => row.HourAt < from && row.HourAt >= from.AddDays(-UsualDays)).ToList();
        var gap = recent.Count < RecentHours
            ? new RiskFactor(
                RiskFactorKind.HoursWithoutValues, RecentHours - recent.Count, null, null, from, until, sensor.ChannelId)
            : null;
        if (recent.Count < MinimumRecentHours || usual.Count < MinimumUsualHours)
        {
            return new(sensor.ChannelId, false, 0, null, gap);
        }

        var mean = recent.Average(row => row.Mean);
        var before = usual.Average(row => row.Mean);
        var deviation = Math.Sqrt(usual.Average(row => (row.Mean - before) * (row.Mean - before)));
        var far = Math.Max(deviation * FarDeviations, Math.Abs(before) * SmallestShare);
        return new(
            sensor.ChannelId, Math.Abs(mean - before) > far,
            Math.Min((double)recent.Count / RecentHours, (double)usual.Count / UsualHours),
            new(RiskFactorKind.MeanOfSensor, Rounded(mean), Rounded(before), sensor.Unit, from, until, sensor.ChannelId),
            gap);
    }

    private static RiskAssessment AssessFailures(AssetPast past, DateTimeOffset at)
    {
        var recentFrom = at.AddDays(-RecentDays);
        var earliest = recentFrom.AddDays(-EarlierDays);
        var since = past.KnownSince > earliest ? past.KnownSince.Value : earliest;
        var earlierDays = past.KnownSince is null ? 0 : (recentFrom - since).TotalDays;
        if (earlierDays < MinimumEarlierDays)
        {
            return new(RiskKind.FailureTrend, false, RiskConfidence.Insufficient, RiskReason.ShortHistory, [], []);
        }

        var counted = past.Failures.Where(row => row.At >= since && row.At <= at).ToList();
        if (counted.Count < MinimumFailures)
        {
            return new(RiskKind.FailureTrend, false, RiskConfidence.Insufficient, RiskReason.FewFailures, [], []);
        }

        var recent = counted.Where(row => row.At >= recentFrom).ToList();
        var usual = (counted.Count - recent.Count) * RecentDays / earlierDays;
        var (confidence, reason) = OfFailures(counted.Count);
        var downtimes = recent.Count(row => row.Source.Kind is RiskSourceKind.Downtime);
        List<RiskFactor> factors =
        [
            new(RiskFactorKind.Failures, recent.Count, Rounded(usual), null, recentFrom, at, null),
            new(RiskFactorKind.UnplannedDowntimes, downtimes, null, null, recentFrom, at, null),
        ];
        if (counted.Any(row => row.Source.Kind is RiskSourceKind.WorkOrder))
        {
            factors.Add(new(RiskFactorKind.Repairs, recent.Count - downtimes, null, null, recentFrom, at, null));
        }

        return new(
            RiskKind.FailureTrend, recent.Count >= MinimumFailures && recent.Count >= usual * GrowthOfFailures,
            confidence, reason, factors, [.. counted.OrderByDescending(row => row.At).Select(row => row.Source)]);
    }

    /// <summary>How much a number of failures can be relied on.</summary>
    public static (RiskConfidence Confidence, RiskReason Reason) OfFailures(int count) =>
        Of(count, FairFailures, ManyFailures);

    private static (RiskConfidence Confidence, RiskReason Reason) Of(double amount, double fair, double large) =>
        amount >= large ? (RiskConfidence.High, RiskReason.LargeSample)
        : amount >= fair ? (RiskConfidence.Medium, RiskReason.FairSample)
        : (RiskConfidence.Low, RiskReason.SmallSample);

    private static decimal Rounded(double value) => Math.Round((decimal)value, Decimals);

    /// <param name="Mean">Null when there are too few values to compare.</param>
    private sealed record SensorResult(
        Guid ChannelId, bool IsSign, double Coverage, RiskFactor? Mean, RiskFactor? Gap);
}
