using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.WorkPermits;

public enum PermitAction
{
    Edit,
    Submit,
    Review,
    Approve,
    Refuse,
    Withdraw,
    Start,
    Suspend,
    Renew,
    HandBack,
    Close,
}

/// <summary>Why work cannot go on under the permits that it has.</summary>
public enum PermitGap
{
    /// <summary>Nobody has asked for one, or the last one has ended.</summary>
    Missing,

    /// <summary>One is on its way, but it is not started.</summary>
    NotStarted,

    /// <summary>The period has not begun or is over.</summary>
    OutsidePeriod,

    /// <summary>The work has another place, asset, kind or category since the approval.</summary>
    ScopeChanged,

    /// <summary>The type asks for other measures since the approval.</summary>
    MeasuresChanged,

    /// <summary>The person who works is not in the crew.</summary>
    NotInCrew,

    /// <summary>Somebody of the crew misses a skill that the type asks for.</summary>
    CrewUnqualified,
}

/// <summary>The only authority about which step of a permit is possible in which state.</summary>
public static class PermitRules
{
    /// <param name="isStarted">True when the crew has been at the place under this permit.</param>
    public static bool Allows(WorkPermitState state, bool isStarted, PermitAction action) => action switch
    {
        PermitAction.Edit or PermitAction.Submit => state is WorkPermitState.Draft,
        PermitAction.Review => state is WorkPermitState.Submitted,
        PermitAction.Approve => state is WorkPermitState.Reviewed,
        PermitAction.Refuse => state is WorkPermitState.Submitted or WorkPermitState.Reviewed,
        PermitAction.Withdraw => state is WorkPermitState.Draft or WorkPermitState.Submitted
            or WorkPermitState.Reviewed or WorkPermitState.Approved,
        PermitAction.Start => state is WorkPermitState.Approved,
        PermitAction.Suspend => state is WorkPermitState.Approved or WorkPermitState.Active,
        PermitAction.Renew => state is WorkPermitState.Approved or WorkPermitState.Active
            or WorkPermitState.Suspended or WorkPermitState.Expired,
        PermitAction.HandBack => IsOwed(state, isStarted),
        PermitAction.Close => state is WorkPermitState.HandedBack,
        _ => false,
    };

    /// <summary>True while the place was used and nobody has handed it back.</summary>
    public static bool IsOwed(WorkPermitState state, bool isStarted) => isStarted
        && (state is WorkPermitState.Active or WorkPermitState.Suspended or WorkPermitState.Expired);

    /// <summary>
    /// Nobody decides about a permit under which they work or for which they have asked. It looks at the person, so a second
    /// role changes nothing.
    /// </summary>
    /// <param name="userId">The user who wants to decide.</param>
    /// <param name="applicantId">The user who asked.</param>
    /// <param name="workers">The users of the crew and the one who is assigned to the work.</param>
    public static bool MayDecide(Guid userId, Guid applicantId, IReadOnlyCollection<Guid> workers)
    {
        ArgumentNullException.ThrowIfNull(workers);
        return userId != applicantId && !workers.Contains(userId);
    }

    /// <summary>True while the permit speaks of the work as it is now.</summary>
    public static bool Fits(WorkPermit permit, WorkOrder work)
    {
        ArgumentNullException.ThrowIfNull(permit);
        ArgumentNullException.ThrowIfNull(work);
        return permit.ScopeLocationId == work.LocationId && permit.ScopeAssetId == work.AssetId
            && permit.ScopeWorkTypeId == work.WorkTypeId && permit.ScopeCategoryId == work.CategoryId;
    }

    /// <summary>The work can still be done, so a permit for it makes sense.</summary>
    internal static bool TakesPermits(WorkOrderStatus status) => WorkOrderRules.Allows(status, WorkOrderAction.Edit);
}
