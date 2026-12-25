using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Sla;

/// <summary>How a period ended.</summary>
public enum SlaOutcome
{
    Closed,
    Cancelled,
}

/// <summary>
/// The clock of one piece of work, from its beginning or its reopening to its end. It keeps the versions of the policy
/// and the calendar that were in force at its start. An ended period never changes.
/// </summary>
public sealed class SlaPeriod : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid PolicyId { get; init; }

    public required Guid CalendarId { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Such a period has no target for the first response. That one was given long ago.</summary>
    public required bool IsReopened { get; init; }

    /// <summary>The priority that the targets were computed with.</summary>
    public required WorkPriority Priority { get; set; }

    /// <summary>Empty when there is no such target.</summary>
    public DateTimeOffset? ResponseDueAt { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }

    /// <summary>Empty when the policy has no target for the priority.</summary>
    public DateTimeOffset? ResolutionDueAt { get; set; }

    /// <summary>Set exactly while the clock stands still.</summary>
    public DateTimeOffset? PausedAt { get; set; }

    /// <summary>The working time of all pauses that are over.</summary>
    public TimeSpan PausedTime { get; set; }

    /// <summary>Set exactly together with the outcome.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    public SlaOutcome? Outcome { get; set; }

    /// <summary>The rules that were in force at the start. Empty when there were none.</summary>
    public List<EscalationLevel> EscalationLevels { get; set; } = [];

    /// <summary>The highest level that was reached. It never goes back, so no level comes twice.</summary>
    public int EscalatedLevel { get; set; }

    /// <summary>Empty when no level is left, and while nobody has to work on it.</summary>
    public DateTimeOffset? NextEscalationAt { get; set; }

    /// <summary>Exactly at the target is still in time.</summary>
    public static bool IsLate(DateTimeOffset? dueAt, DateTimeOffset at) => at > dueAt;
}
