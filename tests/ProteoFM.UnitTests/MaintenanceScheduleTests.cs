using System.Globalization;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class MaintenanceScheduleTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void TheStartIsTheFirstPeriodAndThe31stComesBackAfterAShortMonth() =>
        Assert.Equal(
            ["2027-01-31", "2027-02-28", "2027-03-31", "2027-04-30", "2027-05-31"],
            Days(Schedule(RecurrenceUnit.Month, 1, "2027-01-31").After(null).Take(5)));

    [Fact]
    public void ALeapYearGivesThe29th() =>
        Assert.Equal(
            ["2028-02-29", "2028-03-31"],
            Days(Schedule(RecurrenceUnit.Month, 1, "2027-01-31").After(Day("2028-01-31")).Take(2)));

    /// <summary>In Berlin 02:30 does not exist on 28 March 2027 and comes twice on 31 October 2027.</summary>
    [Theory]
    [InlineData("2027-03-27", 480, "2027-03-27T07:00Z", "2027-03-28T06:00Z")]
    [InlineData("2027-03-27", 150, "2027-03-27T01:30Z", "2027-03-28T01:00Z")]
    [InlineData("2027-10-30", 150, "2027-10-30T00:30Z", "2027-10-31T00:30Z")]
    public void TheTimeOfTheDayStaysTheSameWhenTheClockChanges(string start, int minute, string first, string second)
    {
        var periods = (Schedule(RecurrenceUnit.Day, 1, start) with { LocalMinute = minute }).After(null).Take(2);

        Assert.Equal([At(first), At(second)], periods.Select(period => period.At));
    }

    /// <summary>A weekly plan of the summer. After the last summer the end stops it.</summary>
    [Fact]
    public void ASeasonGivesPeriodsOnlyInItsMonths()
    {
        var summer = Schedule(RecurrenceUnit.Week, 1, "2027-05-03") with
        {
            Months = [6, 7, 8],
            EndsOn = Day("2028-06-10"),
        };

        var periods = summer.After(null).ToList();

        Assert.Equal(13 + 1, periods.Count);
        Assert.Equal((Day("2027-06-07"), Day("2027-08-30")), (periods[0].On, periods[12].On));
        Assert.Equal(Day("2028-06-05"), periods[^1].On);
    }

    [Fact]
    public void ASkippedDayIsLeftOutAndTheOthersStay() =>
        Assert.Equal(
            ["2027-01-01", "2027-01-15"],
            Days((Schedule(RecurrenceUnit.Week, 1, "2027-01-01") with { SkippedDays = [Day("2027-01-08")] })
                .After(null).Take(2)));

    [Fact]
    public void TheEndIsTheLastPeriod()
    {
        var schedule = Schedule(RecurrenceUnit.Day, 1, "2027-01-01") with { EndsOn = Day("2027-01-02") };

        Assert.Equal(["2027-01-01", "2027-01-02"], Days(schedule.After(null)));
        Assert.Empty(schedule.After(Day("2027-01-02")));
    }

    /// <summary>A yearly plan of March never meets a season in September.</summary>
    [Fact]
    public void ASeasonThatNoPeriodMeetsGivesNothing() =>
        Assert.Empty((Schedule(RecurrenceUnit.Month, 12, "2027-03-31") with { Months = [9] }).After(null));

    [Theory]
    [InlineData(RecurrenceUnit.Day, 1)]
    [InlineData(RecurrenceUnit.Day, 7)]
    [InlineData(RecurrenceUnit.Week, 2)]
    [InlineData(RecurrenceUnit.Month, 1)]
    [InlineData(RecurrenceUnit.Month, 5)]
    public void EveryDayLeadsToTheSamePeriods(RecurrenceUnit unit, int every)
    {
        var schedule = Schedule(unit, every, "2026-01-31");
        var all = schedule.After(null).Take(400).Select(period => period.On).ToList();

        for (var day = Day("2026-01-01"); day < Day("2027-01-01"); day = day.AddDays(1))
        {
            Assert.Equal(all.First(period => period > day), schedule.After(day).First().On);
        }
    }

    private static MaintenanceSchedule Schedule(RecurrenceUnit unit, int every, string start) =>
        new(unit, every, Day(start), 480, Berlin, null, [], []);

    private static DateOnly Day(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private static IEnumerable<string> Days(IEnumerable<Occurrence> periods) =>
        periods.Select(period => period.On.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}
