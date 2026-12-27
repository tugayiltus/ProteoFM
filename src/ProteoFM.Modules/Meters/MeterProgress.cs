using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

/// <summary>A crossing with the present state of its work.</summary>
public sealed record CrossingState(
    int Period, DateTimeOffset CrossedAt, DateTimeOffset? EndedAt, Guid WorkOrderId, WorkOrderStatus Status,
    DateTimeOffset? SubmittedAt)
{
    /// <summary>The maintenance is accepted.</summary>
    public bool IsDone => Status is WorkOrderStatus.Closed && SubmittedAt is not null;

    /// <summary>The work ended without the maintenance.</summary>
    public bool IsDropped => Status is WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected;

    public bool IsOpen => !IsDone && !IsDropped;
}

/// <summary>Where a rule stands: what was maintained last, and how many crossings came after it.</summary>
/// <param name="Done">Null when the start that the planner named counts.</param>
/// <param name="Open">The crossing whose maintenance is not finished.</param>
/// <param name="Dropped">Maintenance that was called off since the start. Each one is passed over.</param>
/// <param name="NextPeriod">The number of the next crossing.</param>
public sealed record MeterProgress(CrossingState? Done, CrossingState? Open, int Dropped, int NextPeriod)
{
    /// <summary>
    /// Follows from the work itself, so a closed work order that is opened again takes its new period back with it.
    /// </summary>
    public static MeterProgress Of(DateTimeOffset startSetAt, IReadOnlyCollection<CrossingState> crossings)
    {
        var done = crossings.Where(row => row.IsDone && row.SubmittedAt >= startSetAt)
            .OrderByDescending(row => row.SubmittedAt).ThenByDescending(row => row.Period).FirstOrDefault();
        return new MeterProgress(
            done,
            crossings.Where(row => row.IsOpen).OrderByDescending(row => row.Period).FirstOrDefault(),
            crossings.Count(row => row.IsDropped
                && (done is null ? row.CrossedAt >= startSetAt : row.Period > done.Period)),
            crossings.Select(row => row.Period).DefaultIfEmpty().Max() + 1);
    }

    /// <summary>The use at which the next maintenance is due.</summary>
    public decimal TargetAfter(decimal start, decimal distance) => start + (distance * (1 + Dropped));
}

public static class MeterConditions
{
    /// <summary>Whether a value breaks the limit. The limit itself is not above and not below.</summary>
    public static bool IsMetBy(this MeterCondition condition, decimal threshold, decimal value) => condition switch
    {
        MeterCondition.Above => value > threshold,
        MeterCondition.Below => value < threshold,
        MeterCondition.Equal => value == threshold,
        _ => throw new ArgumentOutOfRangeException(nameof(condition), condition, "A rule by use has no limit."),
    };
}
