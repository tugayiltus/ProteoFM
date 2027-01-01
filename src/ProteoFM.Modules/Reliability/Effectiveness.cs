namespace ProteoFM.Modules.Reliability;

/// <summary>What the calculation needs and does not have.</summary>
public enum EffectivenessPart
{
    PlannedTime,
    ProducedAmount,
    GoodAmount,
    IdealRate,

    /// <summary>The records count in different units, so their amounts cannot be added.</summary>
    SingleUnit,

    /// <summary>The asset was down for the whole planned time, so it has no speed.</summary>
    RunningTime,
}

/// <param name="DownMinutes">The unplanned downtime within the time of the record.</param>
public sealed record ProductionTime(
    int? PlannedMinutes, decimal? Produced, decimal? Good, decimal? IdealPerHour, string Unit, double DownMinutes);

/// <summary>Each figure is a share, and 1 is the whole. All are null as soon as one part is missing.</summary>
public sealed record EffectivenessFigures(
    decimal? Availability, decimal? Performance, decimal? Quality, decimal? Effectiveness,
    IReadOnlyList<EffectivenessPart> Missing);

/// <summary>
/// Overall equipment effectiveness: availability times performance times quality. It uses only amounts that somebody
/// entered (ADR-0084).
/// </summary>
public static class EffectivenessMethod
{
    private const int Decimals = 4;
    private const int MinutesOfHour = 60;

    public static EffectivenessFigures Calculate(IReadOnlyCollection<ProductionTime> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var missing = new List<EffectivenessPart>();
        Require(EffectivenessPart.PlannedTime, records.All(row => row.PlannedMinutes is not null));
        Require(
            EffectivenessPart.ProducedAmount,
            records.All(row => row.Produced is not null) && records.Any(row => row.Produced > 0));
        Require(EffectivenessPart.GoodAmount, records.All(row => row.Good is not null));
        Require(EffectivenessPart.IdealRate, records.All(row => row.IdealPerHour is not null));
        if (records.Select(row => row.Unit).Distinct(StringComparer.Ordinal).Count() > 1)
        {
            missing.Add(EffectivenessPart.SingleUnit);
        }

        if (missing.Count > 0)
        {
            return Without(missing);
        }

        var planned = records.Sum(row => (decimal)row.PlannedMinutes!.Value);
        var running = records.Sum(RunningOf);
        var possible = records.Sum(row => row.IdealPerHour!.Value * RunningOf(row) / MinutesOfHour);
        if (possible <= 0)
        {
            return Without([EffectivenessPart.RunningTime]);
        }

        var produced = records.Sum(row => row.Produced!.Value);
        var availability = running / planned;
        var performance = produced / possible;
        var quality = records.Sum(row => row.Good!.Value) / produced;
        return new(
            Math.Round(availability, Decimals), Math.Round(performance, Decimals), Math.Round(quality, Decimals),
            Math.Round(availability * performance * quality, Decimals), []);

        void Require(EffectivenessPart part, bool isKnown)
        {
            if (records.Count == 0 || !isKnown)
            {
                missing.Add(part);
            }
        }
    }

    private static EffectivenessFigures Without(IReadOnlyList<EffectivenessPart> missing) =>
        new(null, null, null, null, missing);

    private static decimal RunningOf(ProductionTime row) =>
        Math.Max(0, row.PlannedMinutes!.Value - (decimal)row.DownMinutes);
}
