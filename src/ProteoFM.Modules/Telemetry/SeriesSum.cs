namespace ProteoFM.Modules.Telemetry;

/// <summary>What is known about one part of a period, in the unit of the answer.</summary>
internal sealed class SeriesSum
{
    private decimal _use;
    private decimal _total;
    private decimal? _lowest;
    private decimal? _highest;
    private double _knownSeconds;
    private double _gapSeconds;
    private bool _isEstimated;
    private long _good;
    private long _uncertain;
    private long _bad;
    private long _lower;

    /// <summary>Not yet rounded. Empty when no moment of the time is known.</summary>
    public decimal? Use => _knownSeconds > 0 ? _use : null;

    public decimal UseInGaps { get; private set; }

    public long GapSeconds => (long)Math.Round(_gapSeconds);

    /// <summary>The channel was off for a time in it. That is no gap, but nobody knows the use of that time.</summary>
    public bool IsPartlyOff { get; set; }

    /// <summary>The same part of the channels that counted one after the other.</summary>
    public static SeriesSum Of(IEnumerable<SeriesSum> rows)
    {
        var sum = new SeriesSum();
        foreach (var row in rows)
        {
            sum._use += row._use;
            sum.UseInGaps += row.UseInGaps;
            sum._total += row._total;
            sum._lowest = Lower(sum._lowest, row._lowest);
            sum._highest = Higher(sum._highest, row._highest);
            sum._knownSeconds += row._knownSeconds;
            sum._gapSeconds += row._gapSeconds;
            sum._isEstimated |= row._isEstimated;
            sum.IsPartlyOff |= row.IsPartlyOff;
            sum._good += row._good;
            sum._uncertain += row._uncertain;
            sum._bad += row._bad;
            sum._lower += row._lower;
        }

        return sum;
    }

    public void Add(SlotSum row, Conversion conversion)
    {
        var count = row.Good + row.Uncertain;
        _good += row.Good;
        _uncertain += row.Uncertain;
        _bad += row.Bad;
        _lower += row.Lower;
        if (row is not { FirstAt: { } first, LastAt: { } last, Lowest: { } lowest, Highest: { } highest })
        {
            return;
        }

        _use += row.Used * conversion.Factor;
        UseInGaps += row.UsedInGaps * conversion.Factor;
        _gapSeconds += row.GapSeconds;
        _knownSeconds += Math.Max(0, (last - first).TotalSeconds - row.GapSeconds);
        _total += (row.Total * conversion.Factor) + (count * conversion.Shift);
        _lowest = Lower(_lowest, conversion.Apply(lowest));
        _highest = Higher(_highest, conversion.Apply(highest));
    }

    public void AddKnown(double seconds, decimal use, bool isWhole)
    {
        _knownSeconds += seconds;
        _use += use;
        _isEstimated |= isWhole;
    }

    public void AddGap(double seconds) => _gapSeconds += seconds;

    public void AddUseInGap(decimal use) => UseInGaps += use;

    public SeriesPart Describe(DateTimeOffset startAt, DateTimeOffset endAt, bool isCounter)
    {
        var count = _good + _uncertain;
        var showsValues = !isCounter && count > 0;
        return new SeriesPart(
            startAt, endAt, isCounter ? Rounded(Use) : null, isCounter && _isEstimated,
            showsValues ? Rounded(_total / count) : null, showsValues ? Rounded(_lowest) : null,
            showsValues ? Rounded(_highest) : null, _good, _uncertain, _bad, _lower, GapSeconds);
    }

    internal static decimal? Rounded(decimal? value) =>
        value is { } known ? decimal.Round(known, Meters.MeterValues.Decimals) : null;

    private static decimal? Lower(decimal? one, decimal? other) => one is null || other < one ? other : one;

    private static decimal? Higher(decimal? one, decimal? other) => one is null || other > one ? other : one;
}
