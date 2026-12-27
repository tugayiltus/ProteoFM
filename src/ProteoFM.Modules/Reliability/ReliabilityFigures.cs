namespace ProteoFM.Modules.Reliability;

public enum AssetCondition
{
    Running,
    PlannedStop,
    UnplannedStop,
}

/// <param name="From">The first moment.</param>
/// <param name="To">The first moment after it.</param>
/// <param name="Condition">What the asset did in this time.</param>
public sealed record ConditionStretch(DateTimeOffset From, DateTimeOffset To, AssetCondition Condition);

/// <summary>A downtime as the figures see it. Without an end it is still going on.</summary>
public sealed record Standstill(DateTimeOffset Start, DateTimeOffset? End, bool IsPlanned);

/// <summary>
/// What an asset did between two moments (ADR-0051). Moments are compared in UTC, so the length of a day comes from the
/// clock of the site and is never assumed to be 24 hours.
/// </summary>
/// <param name="Observed">The whole time.</param>
/// <param name="Unplanned">The time in which it stood still and nobody had planned it.</param>
/// <param name="Planned">The rest of the time in which it stood still.</param>
/// <param name="Failures">How often it stopped unplanned. Overlapping records are one failure.</param>
/// <param name="Stretches">The time without gaps, in order.</param>
public sealed record ReliabilityFigures(
    TimeSpan Observed, TimeSpan Unplanned, TimeSpan Planned, int Failures, IReadOnlyList<ConditionStretch> Stretches)
{
    public TimeSpan Standing => Unplanned + Planned;

    public TimeSpan Running => Observed - Standing;

    /// <summary>The running time for each failure, or null when nothing failed.</summary>
    public TimeSpan? BetweenFailures => Failures == 0 ? null : Running / Failures;

    /// <param name="from">The first moment of the range.</param>
    /// <param name="to">The first moment after the range, later than the first one.</param>
    /// <param name="stops">Every downtime that touches the range.</param>
    public static ReliabilityFigures Between(
        DateTimeOffset from, DateTimeOffset to, IReadOnlyCollection<Standstill> stops)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(to, from);
        var stretches = Stretch(from, to, stops);
        return new ReliabilityFigures(
            to - from, Sum(stretches, AssetCondition.UnplannedStop), Sum(stretches, AssetCondition.PlannedStop),
            CountFailures(from, to, stops), stretches);
    }

    private static TimeSpan Sum(List<ConditionStretch> stretches, AssetCondition condition) =>
        stretches.Where(row => row.Condition == condition)
            .Aggregate(TimeSpan.Zero, (sum, row) => sum + (row.To - row.From));

    /// <summary>Walks over all beginnings and ends, and knows after each how many stops are going on.</summary>
    private static List<ConditionStretch> Stretch(
        DateTimeOffset from, DateTimeOffset to, IEnumerable<Standstill> stops)
    {
        var changes = new List<(DateTimeOffset At, int Planned, int Unplanned)> { (to, 0, 0) };
        foreach (var stop in stops)
        {
            var start = stop.Start > from ? stop.Start : from;
            var end = stop.End < to ? stop.End.Value : to;
            if (start < end)
            {
                var (planned, unplanned) = stop.IsPlanned ? (1, 0) : (0, 1);
                changes.Add((start, planned, unplanned));
                changes.Add((end, -planned, -unplanned));
            }
        }

        var stretches = new List<ConditionStretch>();
        var (reached, openPlanned, openUnplanned) = (from, 0, 0);
        foreach (var moment in changes.GroupBy(row => row.At).OrderBy(group => group.Key))
        {
            if (moment.Key > reached)
            {
                Add(stretches, reached, moment.Key, ConditionOf(openPlanned, openUnplanned));
                reached = moment.Key;
            }

            openPlanned += moment.Sum(row => row.Planned);
            openUnplanned += moment.Sum(row => row.Unplanned);
        }

        return stretches;
    }

    private static AssetCondition ConditionOf(int planned, int unplanned) =>
        unplanned > 0 ? AssetCondition.UnplannedStop
        : planned > 0 ? AssetCondition.PlannedStop
        : AssetCondition.Running;

    private static void Add(
        List<ConditionStretch> stretches, DateTimeOffset from, DateTimeOffset to, AssetCondition condition)
    {
        if (stretches.Count > 0 && stretches[^1].Condition == condition)
        {
            stretches[^1] = stretches[^1] with { To = to };
        }
        else
        {
            stretches.Add(new ConditionStretch(from, to, condition));
        }
    }

    /// <summary>Counts the unplanned stops that begin in the range while no other one is going on.</summary>
    private static int CountFailures(DateTimeOffset from, DateTimeOffset to, IEnumerable<Standstill> stops)
    {
        var count = 0;
        DateTimeOffset? reached = null;
        foreach (var stop in stops.Where(row => !row.IsPlanned && row.Start < to).OrderBy(row => row.Start))
        {
            if (stop.Start >= from && !(stop.Start <= reached))
            {
                count++;
            }

            var end = stop.End ?? to;
            reached = reached > end ? reached : end;
        }

        return count;
    }
}
