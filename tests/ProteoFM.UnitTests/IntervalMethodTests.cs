using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.WorkOrders;
using Xunit;

namespace ProteoFM.UnitTests;

public sealed class IntervalMethodTests
{
    private const int Days = 200;

    [Theory]
    [InlineData(60, 8, 30)] // The usual time gives 12 days, but one step only halves.
    [InlineData(60, 3, 33)]
    [InlineData(20, 4, 25)]
    [InlineData(10, 3, 20)] // One step only doubles.
    public void TheIntervalFollowsTheFailuresInBoundedSteps(int every, int failures, int expected) =>
        Assert.Equal(
            new PlanInterval(RecurrenceUnit.Day, expected),
            IntervalMethod.Propose(new(RecurrenceUnit.Day, every), 0, Days, failures));

    [Fact]
    public void AnIntervalThatFitsStays() =>
        Assert.Null(IntervalMethod.Propose(new(RecurrenceUnit.Day, 33), 0, Days, 3));

    [Fact]
    public void WholeWeeksStayWeeks() =>
        Assert.Equal(
            new PlanInterval(RecurrenceUnit.Week, 4),
            IntervalMethod.Propose(new(RecurrenceUnit.Week, 8), 0, Days, 8));

    [Fact]
    public void TheIntervalIsNeverShorterThanTheWarning() =>
        Assert.Equal(
            new PlanInterval(RecurrenceUnit.Day, 40),
            IntervalMethod.Propose(new(RecurrenceUnit.Day, 60), 40, Days, 8));

    [Theory]
    [InlineData(Days, 2)]
    [InlineData(100, 8)]
    public void TooLittleDataGivesNoFigure(double days, int failures) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => IntervalMethod.Propose(new(RecurrenceUnit.Day, 60), 0, days, failures));
}
