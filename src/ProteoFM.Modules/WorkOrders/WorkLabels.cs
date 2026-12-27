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

/// <summary>
/// The columns of the board and the counters beside them. Every state but the request that waits for a decision has one
/// (ADR-0064).
/// </summary>
public enum WorkColumn
{
    New,
    Read,
    Started,
    Paused,
    Finished,
    Cancelled,
    Postponed,
    InReview,

    /// <summary>A request that never became work. It has a counter of its own and is in no total.</summary>
    Rejected,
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

    private static readonly Dictionary<WorkColumn, WorkOrderStatus[]> Columns = new()
    {
        [WorkColumn.New] = [WorkOrderStatus.Open, WorkOrderStatus.Assigned],
        [WorkColumn.Read] = [WorkOrderStatus.Viewed],
        [WorkColumn.Started] = [WorkOrderStatus.InProgress],
        [WorkColumn.Paused] = [WorkOrderStatus.OnHold],
        [WorkColumn.Finished] = [WorkOrderStatus.Closed],
        [WorkColumn.Cancelled] = [WorkOrderStatus.Cancelled],
        [WorkColumn.Postponed] = [WorkOrderStatus.Postponed],
        [WorkColumn.InReview] = [WorkOrderStatus.PendingReview],
        [WorkColumn.Rejected] = [WorkOrderStatus.Rejected],
    };

    /// <summary>The sources that something in the system can be. The others have a name only.</summary>
    public static IReadOnlySet<WorkSource> Offered { get; } = new HashSet<WorkSource>
    {
        WorkSource.Event, WorkSource.Template,
    };

    public static IReadOnlyList<WorkOrderStatus> StatesOf(WorkStage stage) => States[stage];

    public static IReadOnlyList<WorkOrderStatus> StatesOf(WorkColumn column) => Columns[column];

    /// <returns>Null for a request that waits for a decision.</returns>
    public static WorkColumn? ColumnOf(WorkOrderStatus status) => Columns
        .Where(row => row.Value.Contains(status)).Select(row => (WorkColumn?)row.Key).SingleOrDefault();

    /// <returns>Null for a request that waits, and for work that was cancelled or rejected.</returns>
    public static WorkStage? StageOf(WorkOrderStatus status) => States
        .Where(row => row.Value.Contains(status)).Select(row => (WorkStage?)row.Key).SingleOrDefault();
}
