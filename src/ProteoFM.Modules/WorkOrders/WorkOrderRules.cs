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
    View,
    Start,
    Hold,
    Resume,
    Submit,
    Close,
    Return,
    Reopen,
    Postpone,
    AddTime,
    AddFile,
    Escalate,
    BindProcedure,
    AddDependent,
}

/// <summary>The only authority about which action is possible in which state.</summary>
public static class WorkOrderRules
{
    public static bool Allows(WorkOrderStatus status, WorkOrderAction action) => action switch
    {
        WorkOrderAction.Approve or WorkOrderAction.Reject or WorkOrderAction.CancelRequest
            or WorkOrderAction.AddRequestPhoto =>
            status is WorkOrderStatus.PendingApproval,
        WorkOrderAction.Assign or WorkOrderAction.Escalate => IsAssignable(status),
        WorkOrderAction.Edit or WorkOrderAction.Cancel or WorkOrderAction.AddFile
            or WorkOrderAction.AddDependent =>
            IsAssignable(status) || status is WorkOrderStatus.Postponed,
        WorkOrderAction.Claim => status is WorkOrderStatus.Open,
        WorkOrderAction.View => status is WorkOrderStatus.Assigned,
        WorkOrderAction.Start => status is WorkOrderStatus.Assigned or WorkOrderStatus.Viewed,
        WorkOrderAction.Hold or WorkOrderAction.Submit => status is WorkOrderStatus.InProgress,
        WorkOrderAction.AddTime => status is WorkOrderStatus.InProgress or WorkOrderStatus.OnHold,

        // Returned work is in progress without a timer. The database refuses a second one.
        WorkOrderAction.Resume => status is WorkOrderStatus.OnHold or WorkOrderStatus.InProgress,
        WorkOrderAction.Close or WorkOrderAction.Return => status is WorkOrderStatus.PendingReview,
        WorkOrderAction.Reopen => status is WorkOrderStatus.Closed,
        WorkOrderAction.BindProcedure => status is WorkOrderStatus.Open or WorkOrderStatus.Assigned
            or WorkOrderStatus.Viewed or WorkOrderStatus.Postponed,
        WorkOrderAction.Postpone =>
            status is WorkOrderStatus.Open or WorkOrderStatus.Assigned or WorkOrderStatus.Viewed,
        _ => false,
    };

    /// <summary>
    /// A procedure is chosen or changed only before the first start. Afterwards there can be answers to its questions.
    /// </summary>
    internal static bool MayBindProcedure(WorkOrder work) =>
        work.RoundStartedAt is null && Allows(work.Status, WorkOrderAction.BindProcedure);

    internal static void RequireNotBegun(this WorkOrder work)
    {
        if (!MayBindProcedure(work))
        {
            throw WorkOrderRefusals.WrongStatus();
        }
    }

    /// <summary>The state of work that was just assigned. A queue alone leaves it open.</summary>
    public static WorkOrderStatus StatusFor(Guid? assigneeId) =>
        assigneeId is null ? WorkOrderStatus.Open : WorkOrderStatus.Assigned;

    /// <summary>
    /// Closing, returning and reopening need somebody who had no part in the work, whatever roles the person has.
    /// </summary>
    /// <param name="userId">The user who wants to review.</param>
    /// <param name="assigneeUserId">The user who is assigned.</param>
    /// <param name="workers">The users who delivered the work or have time on it.</param>
    public static bool MayReview(Guid userId, Guid? assigneeUserId, IReadOnlySet<Guid> workers)
    {
        ArgumentNullException.ThrowIfNull(workers);
        return userId != assigneeUserId && !workers.Contains(userId);
    }

    /// <summary>True when nobody has to do anything any more.</summary>
    internal static bool IsFinished(WorkOrderStatus status) =>
        status is WorkOrderStatus.Closed or WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected;

    private static bool IsAssignable(WorkOrderStatus status) => status is WorkOrderStatus.Open
        or WorkOrderStatus.Assigned or WorkOrderStatus.Viewed or WorkOrderStatus.InProgress or WorkOrderStatus.OnHold;
}
