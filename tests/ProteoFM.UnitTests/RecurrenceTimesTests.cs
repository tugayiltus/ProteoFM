using System.Globalization;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class RecurrenceTimesTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void TheLastDayOfALongMonthComesBackAfterAShortOne()
    {
        var rule = Rule(RecurrenceUnit.Month, 1, new DateOnly(2027, 1, 31), 600);

        Assert.Equal(["2027-02-28", "2027-03-31", "2027-04-30", "2027-05-31"], Days(rule, "2027-01-31T12:00Z", 4));
        Assert.Equal(
            ["2028-02-29"], Days(Rule(RecurrenceUnit.Month, 12, new DateOnly(2024, 2, 29), 0), "2027-03-01T12:00Z", 1));
    }

    [Theory]
    [InlineData(RecurrenceUnit.Day, 10, "2027-01-11")]
    [InlineData(RecurrenceUnit.Week, 2, "2027-01-15")]
    [InlineData(RecurrenceUnit.Month, 3, "2027-04-01")]
    [InlineData(RecurrenceUnit.Day, 365, "2028-01-01")]
    public void EachUnitCountsFromTheAnchor(RecurrenceUnit unit, int every, string expected) =>
        Assert.Equal([expected], Days(Rule(unit, every, new DateOnly(2027, 1, 1), 0), "2027-01-01T12:00Z", 1));

    /// <summary>In Berlin 02:30 does not exist on 28 March 2027 and comes twice on 31 October 2027.</summary>
    [Theory]
    [InlineData("2027-03-26T12:00Z", 480, "2027-03-27T07:00Z", "2027-03-28T06:00Z")]
    [InlineData("2027-03-26T12:00Z", 150, "2027-03-27T01:30Z", "2027-03-28T01:00Z")]
    [InlineData("2027-10-29T12:00Z", 150, "2027-10-30T00:30Z", "2027-10-31T00:30Z")]
    public void TheMinuteStaysTheSameAtTheSite(string from, int minute, string first, string second)
    {
        var start = At(from);
        var rule = Rule(RecurrenceUnit.Day, 1, DateOnly.FromDateTime(start.UtcDateTime), minute);

        var one = rule.NextByCalendar(Berlin, start);
        var two = rule.NextByCalendar(Berlin, one.At);

        Assert.Equal((At(first), At(second)), (one.At, two.At));
    }

    [Fact]
    public void MissedDaysAreLeftOut()
    {
        var rule = Rule(RecurrenceUnit.Day, 3, new DateOnly(2027, 1, 1), 0);

        Assert.Equal(["2027-01-13"], Days(rule, "2027-01-11T00:00Z", 1));
    }

    [Fact]
    public void ADayThatWasMadeDoesNotComeAgainWhenTheZoneOfTheSiteChanges()
    {
        var rule = Rule(RecurrenceUnit.Day, 1, new DateOnly(2027, 1, 1), 360);
        var made = rule.NextByCalendar(Berlin, At("2027-01-01T12:00Z"));
        rule.Await(made, made.At);

        rule.Follow(Guid.NewGuid(), TimeZoneInfo.FindSystemTimeZoneById("America/New_York"), made.At);

        Assert.Equal(new DateOnly(2027, 1, 2), made.On);
        Assert.Equal((new DateOnly(2027, 1, 2), new DateOnly(2027, 1, 3)), (rule.LastOn, rule.NextOn));
    }

    [Theory]
    [InlineData("2027-01-02T06:00Z", "2027-01-02", "2027-01-03")]
    [InlineData("2027-01-05T07:00Z", "2027-01-05", "2027-01-06")]
    [InlineData("2027-01-05T05:00Z", "2027-01-04", "2027-01-05")]
    public void OnePieceOfWorkStandsForEveryDayUntilNow(string made, string last, string next)
    {
        var rule = Rule(RecurrenceUnit.Day, 1, new DateOnly(2027, 1, 1), 360);
        var start = At("2027-01-01T12:00Z");
        rule.Await(rule.NextByCalendar(TimeZoneInfo.Utc, start), start);

        rule.Follow(Guid.NewGuid(), TimeZoneInfo.Utc, At(made));

        Assert.Equal((Day(last), Day(next)), (rule.LastOn, rule.NextOn));
    }

    [Fact]
    public void ALaterTimeOfADayThatWasMadeDoesNotCount()
    {
        var rule = Rule(RecurrenceUnit.Day, 1, new DateOnly(2027, 1, 1), 1080);
        rule.LastOn = new DateOnly(2027, 1, 5);

        Assert.Equal(["2027-01-06"], Days(rule, "2027-01-05T07:00Z", 1));
    }

    [Fact]
    public void AnEarlierClosingLeavesOutTheDaysThatWereMade()
    {
        var rule = Rule(RecurrenceUnit.Day, 2, new DateOnly(2027, 1, 1), null);
        rule.LastOn = new DateOnly(2027, 1, 3);

        var next = rule.NextAfterClosing(TimeZoneInfo.Utc, At("2027-01-01T09:00Z"));

        Assert.Equal(new Occurrence(new DateOnly(2027, 1, 5), At("2027-01-05T09:00Z")), next);
    }

    [Fact]
    public void AClosingCountsAtTheSite()
    {
        var rule = Rule(RecurrenceUnit.Month, 1, new DateOnly(2027, 1, 1), null);

        // 23:30 UTC is already 31 January in Berlin.
        var next = rule.NextAfterClosing(Berlin, At("2027-01-30T23:30Z"));

        Assert.Equal(new Occurrence(new DateOnly(2027, 2, 28), At("2027-02-27T23:30Z")), next);
    }

    [Theory]
    [InlineData("2027-01-02", null)]
    [InlineData("2027-01-01", RecurrenceOutcome.Finished)]
    public void TheEndDateIsTheLastDay(string endsOn, RecurrenceOutcome? outcome)
    {
        var rule = Rule(
            RecurrenceUnit.Day, 1, new DateOnly(2027, 1, 1), 0, DateOnly.Parse(endsOn, CultureInfo.InvariantCulture));
        var now = At("2027-01-01T12:00Z");

        rule.Await(rule.NextByCalendar(TimeZoneInfo.Utc, now), now);

        Assert.Equal(outcome, rule.Outcome);
        Assert.Equal(outcome is null, rule.NextAt is not null);
        Assert.Equal(outcome is null, rule.EndedAt is null);
    }

    private static DateOnly Day(string text) => DateOnly.Parse(text, CultureInfo.InvariantCulture);

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);

    private static List<string> Days(Recurrence rule, string from, int count)
    {
        var days = new List<string>();
        var now = At(from);
        for (var number = 0; number < count; number++)
        {
            var next = rule.NextByCalendar(Berlin, now);
            days.Add(next.On.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            now = next.At;
        }

        return days;
    }

    private static Recurrence Rule(
        RecurrenceUnit unit, int every, DateOnly anchor, int? minute, DateOnly? endsOn = null) => new()
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            SourceId = Guid.NewGuid(),
            LatestId = Guid.NewGuid(),
            Number = 1,
            Mode = minute is null ? RecurrenceMode.Closing : RecurrenceMode.Calendar,
            Unit = unit,
            Every = every,
            LocalMinute = minute,
            EndsOn = endsOn,
            AnchorOn = anchor,
            CreatedBy = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UnixEpoch,
        };
}
