namespace ProteoFM.Modules.WorkOrders;

/// <summary>What a person does with a request or a piece of work.</summary>
public enum WorkOrderAction
{
    Approve,
    Reject,
    CancelRequest,
    AddRequestPhoto,
    Assign,
    Edit,
    Cancel,
    Claim,
}

/// <summary>The only authority about which action is possible in which state.</summary>
public static class WorkOrderRules
{
    public static bool Allows(WorkOrderStatus status, WorkOrderAction action) => action switch
    {
        WorkOrderAction.Approve or WorkOrderAction.Reject or WorkOrderAction.CancelRequest
            or WorkOrderAction.AddRequestPhoto =>
            status is WorkOrderStatus.PendingApproval,
        WorkOrderAction.Assign => IsAssignable(status),
        WorkOrderAction.Edit or WorkOrderAction.Cancel => IsAssignable(status) || status is WorkOrderStatus.Postponed,
        WorkOrderAction.Claim => status is WorkOrderStatus.Open,
        _ => false,
    };

    /// <summary>The state of work that was just assigned. A queue alone leaves it open.</summary>
    public static WorkOrderStatus StatusFor(Guid? assigneeId) =>
        assigneeId is null ? WorkOrderStatus.Open : WorkOrderStatus.Assigned;

    private static bool IsAssignable(WorkOrderStatus status) => status is WorkOrderStatus.Open
        or WorkOrderStatus.Assigned or WorkOrderStatus.Viewed or WorkOrderStatus.InProgress or WorkOrderStatus.OnHold;
}
