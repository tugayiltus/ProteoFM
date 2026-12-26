using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>How a step ended.</summary>
public enum ApprovalDecision
{
    Approved,
    Rejected,

    /// <summary>Nobody has to decide any more, because the request was taken back.</summary>
    Ended,
}

/// <summary>
/// One person who has to agree before the planners decide about a request. The steps of a request open one after the other.
/// They have their own times and do not count as the first answer to the requester.
/// </summary>
public sealed class RequestApprovalStep : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>Counts up from one.</summary>
    public required int Position { get; init; }

    /// <summary>The membership of the person who decides now. Passing the step on changes it.</summary>
    public required Guid ApproverId { get; set; }

    /// <summary>The time for the decision. It starts again when the step is passed on.</summary>
    public int? AllowedMinutes { get; init; }

    /// <summary>When it was the turn of the present approver. Empty while an earlier step is open.</summary>
    public DateTimeOffset? OpenedAt { get; set; }

    public DateTimeOffset? DueAt { get; set; }

    /// <summary>When others were told that the time has passed.</summary>
    public DateTimeOffset? EscalatedAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public ApprovalDecision? Decision { get; set; }

    /// <summary>What the approver wrote, for the organization.</summary>
    public string? Reason { get; set; }
}
