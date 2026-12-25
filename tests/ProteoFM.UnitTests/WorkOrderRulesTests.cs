using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class WorkOrderRulesTests
{
    // One letter for each action that is possible: Approve, Reject, cancel a reQuest, add a Photo, aSsign, Edit,
    // Cancel, cLaim.
    public static readonly TheoryData<WorkOrderStatus, string> Table = new()
    {
        { WorkOrderStatus.PendingApproval, "ARQP" },
        { WorkOrderStatus.Open, "SECL" },
        { WorkOrderStatus.Assigned, "SEC" },
        { WorkOrderStatus.Viewed, "SEC" },
        { WorkOrderStatus.InProgress, "SEC" },
        { WorkOrderStatus.OnHold, "SEC" },
        { WorkOrderStatus.Postponed, "EC" },
        { WorkOrderStatus.PendingReview, "" },
        { WorkOrderStatus.Closed, "" },
        { WorkOrderStatus.Rejected, "" },
        { WorkOrderStatus.Cancelled, "" },
    };

    private static readonly Dictionary<char, WorkOrderAction> Actions = new()
    {
        ['A'] = WorkOrderAction.Approve,
        ['R'] = WorkOrderAction.Reject,
        ['Q'] = WorkOrderAction.CancelRequest,
        ['P'] = WorkOrderAction.AddRequestPhoto,
        ['S'] = WorkOrderAction.Assign,
        ['E'] = WorkOrderAction.Edit,
        ['C'] = WorkOrderAction.Cancel,
        ['L'] = WorkOrderAction.Claim,
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void EachStateAllowsExactlyTheseActions(WorkOrderStatus status, string allowed)
    {
        var possible = Actions.Where(action => WorkOrderRules.Allows(status, action.Value)).Select(action => action.Key);

        Assert.Equal(allowed, string.Concat(possible));
    }

    [Fact]
    public void TheTableKnowsEveryStateAndEveryAction()
    {
        Assert.Equal(Enum.GetValues<WorkOrderStatus>().Length, Table.Count);
        Assert.Equal(Enum.GetValues<WorkOrderAction>().Length, Actions.Count);
    }

    [Fact]
    public void OnlyAPersonMakesWorkAssigned()
    {
        Assert.Equal(WorkOrderStatus.Assigned, WorkOrderRules.StatusFor(Guid.NewGuid()));
        Assert.Equal(WorkOrderStatus.Open, WorkOrderRules.StatusFor(null));
    }
}
