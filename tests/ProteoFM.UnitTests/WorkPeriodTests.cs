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

    private static DateOnly? Day(string? text) =>
        text is null ? null : DateOnly.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
