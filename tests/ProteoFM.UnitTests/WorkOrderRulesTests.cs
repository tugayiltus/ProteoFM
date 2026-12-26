using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class WorkOrderRulesTests
{
    // One letter for each action that is possible: Approve, Reject, cancel a reQuest, add a Photo, aSsign, Edit,
    // Cancel, cLaim, View, start (B for begin), Hold, resUme, submit (D for deliver), close (F for finish), returN,
    // reOpen, posTpone, add time by hand (M), add a file (I), escalate (X),
    // choose a procedure (K), open work for another team (J).
    public static readonly TheoryData<WorkOrderStatus, string> Table = new()
    {
        { WorkOrderStatus.PendingApproval, "ARQP" },
        { WorkOrderStatus.Open, "SECLTIXKJ" },
        { WorkOrderStatus.Assigned, "SECVBTIXKJ" },
        { WorkOrderStatus.Viewed, "SECBTIXKJ" },
        { WorkOrderStatus.InProgress, "SECHUDMIXJ" },
        { WorkOrderStatus.OnHold, "SECUMIXJ" },
        { WorkOrderStatus.Postponed, "ECIKJ" },
        { WorkOrderStatus.PendingReview, "FN" },
        { WorkOrderStatus.Closed, "O" },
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
        ['V'] = WorkOrderAction.View,
        ['B'] = WorkOrderAction.Start,
        ['H'] = WorkOrderAction.Hold,
        ['U'] = WorkOrderAction.Resume,
        ['D'] = WorkOrderAction.Submit,
        ['F'] = WorkOrderAction.Close,
        ['N'] = WorkOrderAction.Return,
        ['O'] = WorkOrderAction.Reopen,
        ['T'] = WorkOrderAction.Postpone,
        ['M'] = WorkOrderAction.AddTime,
        ['I'] = WorkOrderAction.AddFile,
        ['X'] = WorkOrderAction.Escalate,
        ['K'] = WorkOrderAction.BindProcedure,
        ['J'] = WorkOrderAction.AddDependent,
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

    [Fact]
    public void WhoIsAssignedOrTookPartNeverReviewsTheWork()
    {
        var (assignee, helper, planner) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var workers = new HashSet<Guid> { helper };

        Assert.False(WorkOrderRules.MayReview(assignee, assignee, workers));
        Assert.False(WorkOrderRules.MayReview(helper, assignee, workers));
        Assert.True(WorkOrderRules.MayReview(planner, assignee, workers));
        Assert.True(WorkOrderRules.MayReview(planner, null, workers));
    }
}
