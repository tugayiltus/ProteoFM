using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class ReliabilityFiguresTests
{
    private static readonly DateTimeOffset From = At(10, 0);

    private static readonly DateTimeOffset To = At(12, 0);

    private static DateTimeOffset At(int day, int hour) => new(2026, 12, day, hour, 0, 0, TimeSpan.Zero);

    private static Standstill Broken(DateTimeOffset start, DateTimeOffset? end) => new(start, end, IsPlanned: false);

    private static Standstill Planned(DateTimeOffset start, DateTimeOffset? end) => new(start, end, IsPlanned: true);

    private static ReliabilityFigures Read(params Standstill[] stops) => ReliabilityFigures.Between(From, To, stops);

    [Fact]
    public void TimeOutsideOfTheRangeIsCut()
    {
        var figures = Read(Broken(At(9, 22), At(10, 3)), Broken(At(11, 23), At(12, 5)));

        Assert.Equal(TimeSpan.FromHours(4), figures.Standing);
        Assert.Equal(TimeSpan.FromHours(44), figures.Running);
    }

    [Fact]
    public void ADowntimeThatOnlyTouchesTheRangeAddsNothing()
    {
        var figures = Read(Broken(At(9, 0), From), Broken(To, At(13, 0)));

        Assert.Equal(TimeSpan.Zero, figures.Standing);
        Assert.Equal(0, figures.Failures);
        Assert.Equal([new ConditionStretch(From, To, AssetCondition.Running)], figures.Stretches);
    }

    [Fact]
    public void ADowntimeWithoutAnEndGoesOnToTheEndOfTheRange()
    {
        var figures = Read(Broken(At(11, 18), null));

        Assert.Equal(TimeSpan.FromHours(6), figures.Unplanned);
        Assert.Equal(1, figures.Failures);
    }

    [Fact]
    public void TimeThatDowntimesShareCountsOnce()
    {
        var figures = Read(
            Broken(At(10, 1), At(10, 5)), Broken(At(10, 3), At(10, 7)), Broken(At(10, 2), At(10, 4)));

        Assert.Equal(TimeSpan.FromHours(6), figures.Standing);
        Assert.Equal(1, figures.Failures);
    }

    [Fact]
    public void WherePlannedAndUnplannedTimeOverlapItIsUnplanned()
    {
        var figures = Read(Planned(At(10, 1), At(10, 9)), Broken(At(10, 3), At(10, 5)));

        Assert.Equal(TimeSpan.FromHours(2), figures.Unplanned);
        Assert.Equal(TimeSpan.FromHours(6), figures.Planned);
        Assert.Equal(
            [
                new ConditionStretch(From, At(10, 1), AssetCondition.Running),
                new ConditionStretch(At(10, 1), At(10, 3), AssetCondition.PlannedStop),
                new ConditionStretch(At(10, 3), At(10, 5), AssetCondition.UnplannedStop),
                new ConditionStretch(At(10, 5), At(10, 9), AssetCondition.PlannedStop),
                new ConditionStretch(At(10, 9), To, AssetCondition.Running),
            ],
            figures.Stretches);
    }

    [Fact]
    public void TheRunningTimeIsSharedByTheFailures()
    {
        var figures = Read(
            Broken(At(10, 1), At(10, 3)), Broken(At(11, 1), At(11, 3)), Planned(At(11, 10), At(11, 14)));

        Assert.Equal(2, figures.Failures);
        Assert.Equal(TimeSpan.FromHours(20), figures.BetweenFailures);
    }

    [Fact]
    public void AFailureBeforeTheRangeIsNoFailureOfTheRange()
    {
        var figures = Read(Broken(At(9, 22), At(10, 3)), Broken(At(10, 2), At(10, 4)));

        Assert.Equal(TimeSpan.FromHours(4), figures.Unplanned);
        Assert.Equal(0, figures.Failures);
        Assert.Null(figures.BetweenFailures);
    }

    [Fact]
    public void PlannedStopsAreNoFailures()
    {
        var figures = Read(Planned(At(10, 1), At(10, 9)));

        Assert.Equal(TimeSpan.FromHours(8), figures.Standing);
        Assert.Null(figures.BetweenFailures);
    }

    [Theory]
    [InlineData(3, 29, 23)]
    [InlineData(10, 25, 25)]
    [InlineData(6, 1, 24)]
    public void ADayOfTheClockChangeHasItsOwnLength(int month, int day, int hours)
    {
        var date = new DateOnly(2026, month, day);
        var (start, end) = new WorkPeriod(date, date).In("Europe/Berlin", To);

        var figures = ReliabilityFigures.Between(start, end, [Broken(start.AddDays(-1), null)]);

        Assert.Equal(TimeSpan.FromHours(hours), figures.Standing);
    }

    [Fact]
    public void ARangeWithoutTimeIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ReliabilityFigures.Between(From, From, []));
}
