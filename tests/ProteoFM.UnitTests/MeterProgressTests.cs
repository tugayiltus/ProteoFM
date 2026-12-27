using ProteoFM.Modules.Meters;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class MeterProgressTests
{
    private const decimal Distance = 30_000;

    private static readonly DateTimeOffset Start = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(MeterCondition.Above, 249, false)]
    [InlineData(MeterCondition.Above, 250, false)]
    [InlineData(MeterCondition.Above, 251, true)]
    [InlineData(MeterCondition.Below, 251, false)]
    [InlineData(MeterCondition.Below, 250, false)]
    [InlineData(MeterCondition.Below, 249, true)]
    [InlineData(MeterCondition.Equal, 250, true)]
    [InlineData(MeterCondition.Equal, 251, false)]
    public void TheLimitItselfIsNotAboveAndNotBelow(MeterCondition condition, int value, bool isMet) =>
        Assert.Equal(isMet, condition.IsMetBy(250, value));

    [Fact]
    public void ANewCounterKeepsTheUseOfTheOldOne()
    {
        // It showed 900 at the change, the next one began at 100 and showed 250, and the last one began at 0.
        var use = new MeterUse([new(0, 0, 900), new(1, 100, 250), new(2, 0, 40)]);

        Assert.Equal(900, use.TotalOf(0, 900));
        Assert.Equal(900, use.TotalOf(1, 100));
        Assert.Equal(1_050, use.TotalOf(2, 0));
        Assert.Equal(1_090, use.TotalOf(2, 40));
        Assert.Equal(40, use.ShownAt(2, 1_090));
    }

    [Fact]
    public void WithoutWorkTheNamedStartCounts()
    {
        var progress = MeterProgress.Of(Start, []);

        Assert.Null(progress.Done);
        Assert.Null(progress.Open);
        Assert.Equal(1, progress.NextPeriod);
        Assert.Equal(30_500, progress.TargetAfter(500, Distance));
    }

    [Theory]
    [InlineData(WorkOrderStatus.Open)]
    [InlineData(WorkOrderStatus.Assigned)]
    [InlineData(WorkOrderStatus.InProgress)]
    [InlineData(WorkOrderStatus.PendingReview)]
    public void WorkThatNobodyAcceptedYetBeginsNoPeriod(WorkOrderStatus status)
    {
        var progress = MeterProgress.Of(Start, [Crossing(1, status, day: 1)]);

        Assert.Null(progress.Done);
        Assert.Equal(1, progress.Open?.Period);
        Assert.Equal(2, progress.NextPeriod);
    }

    [Fact]
    public void TheMaintenanceThatWasDeliveredLastBeginsThePeriod()
    {
        var progress = MeterProgress.Of(
            Start, [Crossing(1, WorkOrderStatus.Closed, day: 9), Crossing(2, WorkOrderStatus.Closed, day: 4)]);

        Assert.Equal(1, progress.Done?.Period);
        Assert.Equal(3, progress.NextPeriod);
    }

    [Fact]
    public void AStartThatAPlannerNamedLaterTakesTheLead() =>
        Assert.Null(MeterProgress.Of(Start.AddDays(5), [Crossing(1, WorkOrderStatus.Closed, day: 4)]).Done);

    [Theory]
    [InlineData(WorkOrderStatus.Cancelled)]
    [InlineData(WorkOrderStatus.Rejected)]
    public void MaintenanceThatWasCalledOffPassesOneIntervalOver(WorkOrderStatus status)
    {
        var progress = MeterProgress.Of(
            Start, [Crossing(1, WorkOrderStatus.Closed, day: 2), Crossing(2, status, day: null)]);

        Assert.Equal(1, progress.Done?.Period);
        Assert.Null(progress.Open);
        Assert.Equal(60_000, progress.TargetAfter(0, Distance));
    }

    private static CrossingState Crossing(int period, WorkOrderStatus status, int? day) =>
        new(period, Start.AddDays(1), null, Guid.NewGuid(), status, day is { } days ? Start.AddDays(days) : null);
}
