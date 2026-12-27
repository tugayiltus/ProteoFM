using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What the person who does the work asks for.</summary>
public enum SupportKind
{
    /// <summary>Help from somebody. The work stays with the person.</summary>
    Support,

    /// <summary>That somebody else takes the work over.</summary>
    Handover,
}

public enum SupportState
{
    Waiting,
    Approved,
    Refused,

    /// <summary>The person no longer had the work before anybody decided.</summary>
    Lapsed,
}

/// <summary>
/// What a technician asks the planners for when a pause is not enough (ADR-0064). It changes nothing about the work. Only
/// the decision about a handover does.
/// </summary>
public sealed class WorkSupportRequest : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required SupportKind Kind { get; init; }

    /// <summary>Who had the work and asked.</summary>
    public required Guid MembershipId { get; init; }

    /// <summary>What the person has tried already.</summary>
    public required string Attempted { get; init; }

    /// <summary>The skill or the help that the work needs.</summary>
    public required string Need { get; init; }

    /// <summary>
    /// Waiting stays here also after the work went to somebody else in another way. <see cref="IsWaitingFor"/> tells
    /// whether a decision is still possible.
    /// </summary>
    public required SupportState State { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? DecidedAt { get; set; }

    public Guid? DecidedBy { get; set; }

    public string? DecisionNote { get; set; }

    /// <summary>Who got the work with the approval of a handover.</summary>
    public Guid? ToMembershipId { get; set; }

    internal bool IsWaitingFor(WorkOrder work) =>
        State is SupportState.Waiting && work.AssigneeId == MembershipId && IsInHand(work.Status);

    /// <summary>The states in which the work is with the person who does it.</summary>
    internal static bool IsInHand(WorkOrderStatus status) => status is WorkOrderStatus.Assigned
        or WorkOrderStatus.Viewed or WorkOrderStatus.InProgress or WorkOrderStatus.OnHold;
}
