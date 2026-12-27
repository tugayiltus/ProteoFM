using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Quality;

/// <summary>
/// When a failed inspection of a procedure holds the batch it names. The organization sets it for its own procedure. Without
/// a row nothing is held.
/// </summary>
public sealed class HoldRule : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "hold_rule";

    public required Guid TenantId { get; init; }

    /// <summary>A procedure has one rule at most.</summary>
    public required Guid ProcedureId { get; init; }

    /// <summary>Which failed items open a case.</summary>
    public required AutomaticWork Trigger { get; set; }

    /// <summary>The question whose answer names the batch.</summary>
    public required Guid BatchFieldId { get; set; }

    /// <summary>The question whose answer names the product.</summary>
    public Guid? ProductFieldId { get; set; }

    /// <summary>The title of the work that sets the batch apart.</summary>
    public required string IsolationTitle { get; set; }

    /// <summary>Who changed it last. The work that the rule makes names this person as its author.</summary>
    public required Guid ChangedBy { get; set; }

    public required DateTimeOffset ChangedAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>
/// A batch that waits for a quality decision. The row never changes: what happens later stands in rows of its own, so work
/// that is closed cannot lift the hold.
/// </summary>
public sealed class QualityHold : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "quality_hold";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>The event behind the case. It opens one case, however often it arrives.</summary>
    public required Guid InspectionId { get; init; }

    /// <summary>The answer of the inspection. Empty when nobody named the product.</summary>
    public string? Product { get; init; }

    /// <summary>The answer of the inspection. Empty when nobody named the batch; the case is open all the same.</summary>
    public string? Batch { get; init; }

    /// <summary>The work that sets the batch apart. Empty when the organization has no work type or place in use for it.</summary>
    public Guid? IsolationWorkOrderId { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }
}

/// <summary>Somebody saw that the batch stands apart. It is no decision about the batch.</summary>
public sealed class QualityHoldIsolation : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid HoldId { get; init; }

    /// <summary>Where the batch stands.</summary>
    public required string Place { get; init; }

    public string? Note { get; init; }

    public required Guid ConfirmedBy { get; init; }

    public required DateTimeOffset ConfirmedAt { get; init; }
}

public enum HoldOutcome
{
    /// <summary>The hold ends. The application records who decided it and does not judge the product.</summary>
    Released,

    /// <summary>The batch is not used.</summary>
    Rejected,
}

/// <summary>The one decision of an authorized person. Nothing else ends a hold.</summary>
public sealed class QualityHoldDecision : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid HoldId { get; init; }

    public required HoldOutcome Outcome { get; init; }

    public required string Reason { get; init; }

    public required Guid DecidedBy { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }
}
