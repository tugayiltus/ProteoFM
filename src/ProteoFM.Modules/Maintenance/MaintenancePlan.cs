using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>
/// The planned maintenance of one asset. What it says stands in its revisions. The plan has no site of its own: it goes
/// with its asset.
/// </summary>
public sealed class MaintenancePlan : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    /// <summary>
    /// The last period that was dealt with in order. No revision makes it or an earlier one again.
    /// </summary>
    public DateOnly? LastOn { get; set; }

    /// <summary>When the worker has to look at the plan. Empty for a draft, a suspended plan and after the end.</summary>
    public DateTimeOffset? NextAt { get; set; }

    public DateTimeOffset? SuspendedAt { get; private set; }

    /// <summary>Empty when nobody did it by hand, because the asset or its place is out of use.</summary>
    public Guid? SuspendedBy { get; private set; }

    public string? SuspensionReason { get; private set; }

    /// <summary>Counts the changes of people.</summary>
    public int Version { get; set; } = 1;

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>No new work from now on. The work that exists stays as it is.</summary>
    public void Suspend(DateTimeOffset now, Guid? userId, string? reason)
    {
        NextAt = null;
        (SuspendedAt, SuspendedBy, SuspensionReason) = (now, userId, reason);
    }

    public void Resume() => (SuspendedAt, SuspendedBy, SuspensionReason) = (null, null, null);
}

/// <summary>What a plan says from its publication until the next one. A published revision never changes.</summary>
public sealed class MaintenancePlanRevision : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PlanId { get; init; }

    /// <summary>1, 2, 3 and so on for one plan.</summary>
    public required int Number { get; init; }

    public required string Title { get; set; }

    public required string Description { get; set; }

    public required Guid WorkTypeId { get; set; }

    public required Guid CategoryId { get; set; }

    public required WorkPriority Priority { get; set; }

    /// <summary>How long the maintenance takes. It is the estimate of the work, and the window of the conflict check.</summary>
    public required int EstimateMinutes { get; set; }

    public Guid? AssigneeId { get; set; }

    public Guid? TeamId { get; set; }

    public Guid? DepartmentId { get; set; }

    /// <summary>The procedure and not a version, because the work of each period gets the newest one.</summary>
    public Guid? ProcedureId { get; set; }

    public required RecurrenceUnit Unit { get; set; }

    public required int Every { get; set; }

    public required DateOnly StartsOn { get; set; }

    public DateOnly? EndsOn { get; set; }

    public required int LocalMinute { get; set; }

    public required string TimeZone { get; set; }

    /// <summary>The months of the season. Empty means the whole year.</summary>
    public required List<int> Months { get; set; }

    public required List<DateOnly> SkippedDays { get; set; }

    /// <summary>The work is made this many days before its target.</summary>
    public required int WarningDays { get; set; }

    /// <summary>Why the plan was changed.</summary>
    public string? Reason { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>The work of this revision names this person.</summary>
    public Guid? PublishedBy { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public MaintenanceSchedule ToSchedule() => new(
        Unit, Every, StartsOn, LocalMinute, TimeZoneInfo.FindSystemTimeZoneById(TimeZone), EndsOn, Months, SkippedDays);
}

public enum MaintenanceOccurrenceState
{
    /// <summary>It was moved, and its work is not made yet.</summary>
    Planned,

    /// <summary>Its work order exists.</summary>
    Made,

    /// <summary>Its target passed before the work was made, and a later period has come.</summary>
    Missed,

    /// <summary>Its target passed while the plan was suspended.</summary>
    Suspended,

    /// <summary>It was moved, and a new revision has no such period.</summary>
    Withdrawn,
}

/// <summary>
/// One period of a plan that was made, moved or passed over. The coming ones have no record: the schedule gives them.
/// </summary>
public sealed class MaintenanceOccurrence : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PlanId { get; init; }

    /// <summary>The revision that gave the period, or the one that made its work.</summary>
    public required Guid RevisionId { get; set; }

    /// <summary>The day of the schedule. It names the period, also after a move.</summary>
    public required DateOnly PeriodOn { get; init; }

    /// <summary>The target of the schedule. It never changes.</summary>
    public required DateTimeOffset FirstDueAt { get; init; }

    public required DateTimeOffset DueAt { get; set; }

    public required MaintenanceOccurrenceState State { get; set; }

    public Guid? WorkOrderId { get; set; }
}

/// <summary>One move of a period. It is only added, never changed.</summary>
public sealed class MaintenanceMove : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid OccurrenceId { get; init; }

    public required DateTimeOffset FromDueAt { get; init; }

    public required DateTimeOffset ToDueAt { get; init; }

    public required string Reason { get; init; }

    public required Guid MovedBy { get; init; }

    public required DateTimeOffset MovedAt { get; init; }
}
