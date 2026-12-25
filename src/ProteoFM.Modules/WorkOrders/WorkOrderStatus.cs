namespace ProteoFM.Modules.WorkOrders;

/// <summary>Where a request or a piece of work stands.</summary>
public enum WorkOrderStatus
{
    PendingApproval,
    Open,
    Assigned,
    Viewed,
    InProgress,
    OnHold,
    Postponed,
    PendingReview,
    Closed,
    Rejected,
    Cancelled,
}
