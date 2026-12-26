namespace ProteoFM.Modules.Findings;

internal static class FindingRules
{
    /// <summary>The states in which somebody still has to correct something. Only these can be overdue.</summary>
    public static readonly IReadOnlyList<FindingState> Owed =
        [FindingState.Open, FindingState.InCorrection, FindingState.Reopened];

    public static FindingSeverity SeverityOf(bool isCriticalQuestion) =>
        isCriticalQuestion ? FindingSeverity.Critical : FindingSeverity.Medium;

    public static bool IsOverdue(Finding row, DateTimeOffset now) => Owed.Contains(row.State) && row.DueAt < now;
}
