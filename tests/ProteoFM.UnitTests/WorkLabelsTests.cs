using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class WorkLabelsTests
{
    [Theory]
    [InlineData(WorkOrderStatus.Open, WorkStage.New)]
    [InlineData(WorkOrderStatus.Assigned, WorkStage.New)]
    [InlineData(WorkOrderStatus.Viewed, WorkStage.Read)]
    [InlineData(WorkOrderStatus.InProgress, WorkStage.Started)]
    [InlineData(WorkOrderStatus.OnHold, WorkStage.Started)]
    [InlineData(WorkOrderStatus.Postponed, WorkStage.Started)]
    [InlineData(WorkOrderStatus.PendingReview, WorkStage.Started)]
    [InlineData(WorkOrderStatus.Closed, WorkStage.Completed)]
    [InlineData(WorkOrderStatus.PendingApproval, null)]
    [InlineData(WorkOrderStatus.Rejected, null)]
    [InlineData(WorkOrderStatus.Cancelled, null)]
    public void EachStateBelongsToOneStep(WorkOrderStatus status, WorkStage? stage) =>
        Assert.Equal(stage, WorkLabels.StageOf(status));

    [Fact]
    public void NoStateBelongsToTwoSteps()
    {
        var states = Enum.GetValues<WorkStage>().SelectMany(WorkLabels.StatesOf).ToList();

        Assert.Equal(states.Distinct(), states);
        Assert.Equal(8, states.Count);
    }

    /// <summary>A state without a column would be lost on the board. Only a request that waits has its own counter.</summary>
    [Fact]
    public void EveryStateHasOneColumn()
    {
        Assert.Equal(
            [WorkOrderStatus.PendingApproval],
            Enum.GetValues<WorkOrderStatus>().Where(status => WorkLabels.ColumnOf(status) is null));
        Assert.Equal(
            Enum.GetValues<WorkOrderStatus>().Length - 1,
            Enum.GetValues<WorkColumn>().Sum(column => WorkLabels.StatesOf(column).Count));
    }
}
