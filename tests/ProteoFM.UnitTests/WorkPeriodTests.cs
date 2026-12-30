using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class WorkPeriodTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 22, 30, 0, TimeSpan.Zero);

    private static DateTimeOffset Utc(int month, int day, int hour) => new(2026, month, day, hour, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheSameMomentIsAnotherDayInAnotherZone()
    {
        Assert.Equal((Utc(12, 25, 21), Utc(12, 26, 21)), WorkPeriod.Today.In("Europe/Istanbul", Now));
        Assert.Equal((Utc(12, 25, 5), Utc(12, 26, 5)), WorkPeriod.Today.In("America/New_York", Now));
    }

    [Fact]
    public void TheLastDayBelongsToThePeriod()
    {
        var period = new WorkPeriod(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2));

        Assert.Equal((Utc(12, 1, 0), Utc(12, 3, 0)), period.In("UTC", Now));
    }

    [Fact]
    public void TheDaysOfTheClockChangesHave23And25Hours()
    {
        var spring = new DateOnly(2026, 3, 29);
        var autumn = new DateOnly(2026, 10, 25);

        var (springStart, springEnd) = new WorkPeriod(spring, spring).In("Europe/Berlin", Now);
        var (autumnStart, autumnEnd) = new WorkPeriod(autumn, autumn).In("Europe/Berlin", Now);

        Assert.Equal(TimeSpan.FromHours(23), springEnd - springStart);
        Assert.Equal(TimeSpan.FromHours(25), autumnEnd - autumnStart);
    }

    [Fact]
    public void APeriodWithOneEndIsOpenOnTheOtherSide()
    {
        var (start, end) = new WorkPeriod(null, new DateOnly(2026, 12, 2)).In("UTC", Now);

        Assert.True(start < Now.AddYears(-100));
        Assert.Equal(Utc(12, 3, 0), end);
    }

    [Fact]
    public void AnAddressWithoutDaysHasNoPeriod()
    {
        Assert.Null(WorkPeriod.Read(null, null, null));
        Assert.Null(WorkPeriod.Read(false, null, null));
        Assert.True(WorkPeriod.Read(true, null, null)!.IsToday);
    }

    [Theory]
    [InlineData(true, "2026-12-01", null, "from")]
    [InlineData(true, null, "2026-12-01", "to")]
    [InlineData(null, "2026-12-02", "2026-12-01", "to")]
    [InlineData(null, "0001-01-01", null, "from")]
    [InlineData(null, null, "9999-12-31", "to")]
    public void AMistakeNamesItsField(bool? today, string? from, string? to, string field)
    {
        var refused = Assert.Throws<RejectedException>(() => WorkPeriod.Read(today, Day(from), Day(to)));

        Assert.Equal(["invalid"], Assert.Single(refused.Errors!, error => error.Key == field).Value);
    }

    [Fact]
    public void TheFirstAndTheLastDayCanHaveATimeOfDayAtTheSite()
    {
        var day = new DateOnly(2026, 12, 1);
        var period = WorkPeriod.Read(null, day, day.AddDays(1), new TimeOnly(8, 0), new TimeOnly(17, 0))!;

        // The last moment does not belong to the period, like the end of a whole day.
        Assert.Equal((Utc(12, 1, 8), Utc(12, 2, 17)), period.In("UTC", Now));
        Assert.Equal((Utc(12, 1, 5), Utc(12, 2, 14)), period.In("Europe/Istanbul", Now));
    }

    [Fact]
    public void ATimeOfDayHoldsOnTheDaysOfTheClockChanges()
    {
        var spring = new DateOnly(2026, 3, 29);
        var autumn = new DateOnly(2026, 10, 25);
        TimeOnly one = new(1, 0), four = new(4, 0), missing = new(2, 30);

        var (springStart, springEnd) = new WorkPeriod(spring, spring, one, four).In("Europe/Berlin", Now);
        var (autumnStart, autumnEnd) = new WorkPeriod(autumn, autumn, one, four).In("Europe/Berlin", Now);
        var (skipped, _) = new WorkPeriod(spring, spring, missing).In("Europe/Berlin", Now);

        Assert.Equal(TimeSpan.FromHours(2), springEnd - springStart);
        Assert.Equal(TimeSpan.FromHours(4), autumnEnd - autumnStart);
        // Half past two did not exist on that day. The clock went on at three.
        Assert.Equal(Utc(3, 29, 1), skipped);
    }

    [Theory]
    [InlineData(null, "2026-12-02", "08:00", null, "fromTime")]
    [InlineData("2026-12-01", null, null, "08:00", "toTime")]
    [InlineData("2026-12-01", "2026-12-01", "08:00", "08:00", "toTime")]
    [InlineData("2026-12-01", "2026-12-01", null, "00:00", "toTime")]
    [InlineData("2026-12-01", "2026-12-02", "08:00:30", null, "fromTime")]
    public void AWrongTimeOfDayNamesItsField(string? from, string? to, string? fromTime, string? toTime, string field)
    {
        var refused = Assert.Throws<RejectedException>(
            () => WorkPeriod.Read(null, Day(from), Day(to), Time(fromTime), Time(toTime)));

        Assert.Equal(["invalid"], Assert.Single(refused.Errors!).Value);
        Assert.Equal(field, refused.Errors!.Keys.Single());
    }

    private static TimeOnly? Time(string? text) =>
        text is null ? null : TimeOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private static DateOnly? Day(string? text) =>
        text is null ? null : DateOnly.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
