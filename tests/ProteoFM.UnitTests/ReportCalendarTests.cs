using ProteoFM.Modules.Reports;

namespace ProteoFM.UnitTests;

public sealed class ReportCalendarTests
{
    private const int HalfPastTwo = 150;
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Theory]
    [InlineData("2027-03-31", ReportFrequency.Daily, null, "2027-04-01")]
    [InlineData("2027-03-31", ReportFrequency.Weekly, 3, "2027-04-07")] // A Wednesday.
    [InlineData("2027-03-31", ReportFrequency.Weekly, 7, "2027-04-04")]
    [InlineData("2027-01-28", ReportFrequency.Monthly, 28, "2027-02-28")]
    [InlineData("2027-01-31", ReportFrequency.Monthly, 1, "2027-02-01")]
    public void TheNextDayComesAfterTheLastOne(string after, ReportFrequency frequency, int? day, string next) =>
        Assert.Equal(Day(next), ReportCalendar.NextDay(Day(after), frequency, day));

    [Theory]
    [InlineData(ReportFrequency.Daily, false, "2027-02-28", "2027-02-28")]
    [InlineData(ReportFrequency.Weekly, false, "2027-02-22", "2027-02-28")]
    [InlineData(ReportFrequency.Monthly, false, "2027-02-01", "2027-02-28")]
    [InlineData(ReportFrequency.Daily, true, "2027-03-01", "2027-03-01")]
    [InlineData(ReportFrequency.Weekly, true, "2027-03-01", "2027-03-07")]
    [InlineData(ReportFrequency.Monthly, true, "2027-03-01", "2027-03-31")]
    public void ARunIsAboutTheTimeBeforeItOrAheadOfIt(ReportFrequency frequency, bool looksAhead, string from, string to) =>
        Assert.Equal((Day(from), Day(to)), ReportCalendar.PeriodOf(Day("2027-03-01"), frequency, looksAhead));

    /// <summary>In spring the hour is skipped. In autumn it comes twice.</summary>
    [Theory]
    [InlineData("2027-03-27", "2027-03-28T01:00:00Z")]
    [InlineData("2027-10-30", "2027-10-31T00:30:00Z")]
    public void AChangeOfTheClockGivesOneRunForEachDay(string start, string onTheDay)
    {
        var first = Day(start);
        var change = ReportCalendar.NextDay(first, ReportFrequency.Daily, null);
        var after = ReportCalendar.NextDay(change, ReportFrequency.Daily, null);

        Assert.Equal([first.AddDays(1), first.AddDays(2)], [change, after]);
        var moment = ReportCalendar.MomentOf(change, HalfPastTwo, Berlin);
        Assert.Equal(DateTimeOffset.Parse(onTheDay, System.Globalization.CultureInfo.InvariantCulture), moment);
        Assert.True(ReportCalendar.MomentOf(first, HalfPastTwo, Berlin) < moment);
        Assert.True(moment < ReportCalendar.MomentOf(after, HalfPastTwo, Berlin));
    }

    private static DateOnly Day(string text) => DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
