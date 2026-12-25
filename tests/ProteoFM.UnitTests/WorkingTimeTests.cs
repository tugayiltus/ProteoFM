using ProteoFM.Modules.Sla;

namespace ProteoFM.UnitTests;

public sealed class WorkingTimeTests
{
    /// <summary>Monday to Friday, 08:00 to 12:00 and 13:00 to 17:00 in Berlin. 1 May 2026 is a Friday.</summary>
    private static readonly CalendarVersion Office = new(
        "Europe/Berlin",
        [.. Enumerable.Range(1, 5).SelectMany(day => new[]
        {
            new WorkingHours((DayOfWeek)day, 480, 720), new WorkingHours((DayOfWeek)day, 780, 1020),
        })],
        [new DateOnly(2026, 5, 1)]);

    private static readonly CalendarVersion Always = new(
        "Europe/Berlin", [.. Enum.GetValues<DayOfWeek>().Select(day => new WorkingHours(day, 0, 1440))], []);

    [Theory]
    [InlineData("2026-06-01T09:00+02:00", 60, "2026-06-01T10:00+02:00")] // inside the hours
    [InlineData("2026-06-01T11:30+02:00", 60, "2026-06-01T13:30+02:00")] // over the break
    [InlineData("2026-06-01T11:00+02:00", 60, "2026-06-01T12:00+02:00")] // ends exactly with the period
    [InlineData("2026-06-01T16:30+02:00", 60, "2026-06-02T08:30+02:00")] // over the night
    [InlineData("2026-06-05T16:30+02:00", 60, "2026-06-08T08:30+02:00")] // over the weekend
    [InlineData("2026-04-30T16:30+02:00", 60, "2026-05-04T08:30+02:00")] // over a holiday and the weekend
    [InlineData("2026-06-06T03:00+02:00", 60, "2026-06-08T09:00+02:00")] // begins outside the hours
    [InlineData("2026-06-06T03:00+02:00", 0, "2026-06-06T03:00+02:00")] // nothing to add
    [InlineData("2026-03-27T16:30+01:00", 60, "2026-03-30T08:30+02:00")] // summer time begins on the weekend
    [InlineData("2026-10-23T16:30+02:00", 60, "2026-10-26T08:30+01:00")] // summer time ends on the weekend
    public void WorkingTimeIsAdded(string from, int minutes, string expected)
    {
        var end = WorkingTime.Add(At(from), TimeSpan.FromMinutes(minutes), Office);

        Assert.Equal(At(expected), end);
        Assert.Equal(TimeSpan.FromMinutes(minutes), WorkingTime.Between(At(from), end, Office));
    }

    [Theory]
    [InlineData("2026-03-29T00:00+01:00", "2026-03-30T00:00+02:00", 23)]
    [InlineData("2026-10-25T00:00+02:00", "2026-10-26T00:00+01:00", 25)]
    public void ADayOfTheChangeHasItsRealLength(string from, string to, int hours)
    {
        Assert.Equal(TimeSpan.FromHours(hours), WorkingTime.Between(At(from), At(to), Always));
        Assert.Equal(At(to), WorkingTime.Add(At(from), TimeSpan.FromHours(hours), Always));
    }

    [Fact]
    public void ATargetThatWouldTakeCenturiesStopsAtTheHorizon()
    {
        var minuteOfTheWeek = new CalendarVersion("UTC", [new WorkingHours(DayOfWeek.Monday, 0, 1)], []);
        var from = At("2026-06-01T00:00+00:00");

        Assert.Equal(from + WorkingTime.Horizon, WorkingTime.Add(from, TimeSpan.FromDays(366), minuteOfTheWeek));
        Assert.Equal(from.AddDays(7).AddMinutes(1), WorkingTime.Add(from, TimeSpan.FromMinutes(2), minuteOfTheWeek));
    }

    [Fact]
    public void AnHourThatIsSkippedOrComesTwiceIsCountedOnce()
    {
        // 02:00 to 03:00 does not exist on 29 March and comes twice on 25 October.
        var night = new CalendarVersion(
            "Europe/Berlin", [new(DayOfWeek.Sunday, 60, 150), new(DayOfWeek.Sunday, 150, 240)], []);

        Assert.Equal(
            TimeSpan.FromHours(2),
            WorkingTime.Between(At("2026-03-29T00:00+01:00"), At("2026-03-30T00:00+02:00"), night));
        Assert.Equal(
            TimeSpan.FromHours(4),
            WorkingTime.Between(At("2026-10-25T00:00+02:00"), At("2026-10-26T00:00+01:00"), night));
    }

    [Fact]
    public void TimeDoesNotRunBackwards() =>
        Assert.Equal(
            TimeSpan.Zero,
            WorkingTime.Between(At("2026-06-02T09:00+02:00"), At("2026-06-01T09:00+02:00"), Office));

    [Fact]
    public void ACalendarWithoutHoursIsRefused() =>
        Assert.Throws<InvalidOperationException>(() => WorkingTime.Add(
            At("2026-06-01T09:00+02:00"), TimeSpan.FromMinutes(1), new CalendarVersion("Europe/Berlin", [], [])));

    private static DateTimeOffset At(string text) =>
        DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
