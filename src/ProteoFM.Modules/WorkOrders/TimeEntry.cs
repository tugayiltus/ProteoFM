using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

public enum TimeEntryKind
{
    /// <summary>Measured between start and hold or the end of the work.</summary>
    Timer,

    /// <summary>Entered by hand afterwards.</summary>
    Manual,
}

/// <summary>What the time went into.</summary>
public enum TimeActivity
{
    Work,
    Travel,
    Preparation,
    Documentation,
}

/// <summary>Time that somebody worked on a work order. A person has at most one that is still running.</summary>
public sealed class TimeEntry : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid UserId { get; init; }

    public required TimeEntryKind Kind { get; init; }

    /// <summary>A timer measures the work itself.</summary>
    public TimeActivity Activity { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Empty while the timer runs.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Whole minutes, set together with the end.</summary>
    public int? Minutes { get; set; }

    public string? Note { get; init; }
}
