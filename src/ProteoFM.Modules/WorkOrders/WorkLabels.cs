namespace ProteoFM.Modules.WorkOrders;

/// <summary>What made the work, when it was not a person (ADR-0054).</summary>
public enum WorkSource
{
    AutomaticAlarm,

    /// <summary>A finding of an inspection asked for it.</summary>
    Event,

    StockThreshold,

    /// <summary>A template filled it.</summary>
    Template,

    AiFaultDetection,
    AiPrediction,
    AiAnomaly,
}

/// <summary>How far work has come, in the four steps of the start page. The states behind them stay as they are.</summary>
public enum WorkStage
{
    New,
    Read,
    Started,
    Completed,
}

/// <summary>Maps the words that people use to what is stored. No label is stored a second time.</summary>
public static class WorkLabels
{
    private static readonly Dictionary<WorkStage, WorkOrderStatus[]> States = new()
    {
        [WorkStage.New] = [WorkOrderStatus.Open, WorkOrderStatus.Assigned],
        [WorkStage.Read] = [WorkOrderStatus.Viewed],
        [WorkStage.Started] =
        [
            WorkOrderStatus.InProgress, WorkOrderStatus.OnHold, WorkOrderStatus.Postponed,
            WorkOrderStatus.PendingReview,
        ],
        [WorkStage.Completed] = [WorkOrderStatus.Closed],
    };

    /// <summary>The sources that something in the system can be. The others have a name only.</summary>
    public static IReadOnlySet<WorkSource> Offered { get; } = new HashSet<WorkSource>
    {
        WorkSource.Event, WorkSource.Template,
    };

    public static IReadOnlyList<WorkOrderStatus> StatesOf(WorkStage stage) => States[stage];

    /// <returns>Null for a request that waits, and for work that was cancelled or rejected.</returns>
    public static WorkStage? StageOf(WorkOrderStatus status) => States
        .Where(row => row.Value.Contains(status)).Select(row => (WorkStage?)row.Key).SingleOrDefault();
}
