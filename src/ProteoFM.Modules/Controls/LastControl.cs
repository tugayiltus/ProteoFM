using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Controls;

/// <summary>
/// The control that somebody else makes after work was finished, because the procedure of the work asks for it. Its result is
/// read from its inspection and is stored nowhere, so nothing can turn a failed control into a passed one.
/// </summary>
public sealed class LastControl : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "last_control";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>What is asked: the newest version at the finish of the work. A control that follows a failed one asks the same.</summary>
    public required Guid ProcedureVersionId { get; init; }

    /// <summary>When the work was finished that is looked at. Work that went back is finished once more, at another moment.</summary>
    public required DateTimeOffset FinishedAt { get; init; }

    /// <summary>The failed control that this one repeats.</summary>
    public Guid? PreviousId { get; init; }

    /// <summary>The work went back or was cancelled before there was a result.</summary>
    public DateTimeOffset? CancelledAt { get; set; }

    public string? CancelReason { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
