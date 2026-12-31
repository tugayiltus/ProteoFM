using ProteoFM.Modules.Reports;

namespace ProteoFM.UnitTests;

public sealed class OperationTimeTests
{
    private static readonly DateTimeOffset Morning = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid One = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    [Fact]
    public void TwoPeopleAtTheSameTimeAreTwiceTheLabourAndOnceTheElapsedTime() =>
        Assert.Equal(new OperationTime(40, 20, 0), OperationTime.Of([Span(One, 0, 20), Span(Other, 0, 20)]));

    [Fact]
    public void TheTimeInWhichNobodyWorkedIsNamed() =>
        Assert.Equal(new OperationTime(40, 70, 30), OperationTime.Of([Span(Other, 50, 70), Span(One, 0, 20)]));

    [Fact]
    public void AShortEntryInsideALongOneIsNoWaiting() =>
        Assert.Equal(new OperationTime(80, 70, 0), OperationTime.Of([Span(One, 0, 60), Span(Other, 10, 20), Span(Other, 60, 70)]));

    [Fact]
    public void WithoutEntriesThereIsNoTime() => Assert.Null(OperationTime.Of([]));

    [Fact]
    public void FourWorksInTwoHoursAreTwoInAnHour() => Assert.Equal(2m, OperationTime.Rate(4, 120));

    [Fact]
    public void WithoutTimeThereIsNoRate() => Assert.Null(OperationTime.Rate(4, 0));

    [Fact]
    public void TheMedianIsTheMiddleValueOrTheMeanOfTheTwoInTheMiddle()
    {
        Assert.Equal(20m, OperationTime.Median([90m, 10m, 20m]));
        Assert.Equal(25m, OperationTime.Median([30m, 10m, 90m, 20m]));
        Assert.Null(OperationTime.Median([]));
    }

    private static OperationSpan Span(Guid user, int from, int to) =>
        new(Guid.Empty, user, Morning.AddMinutes(from), Morning.AddMinutes(to), to - from);
}
