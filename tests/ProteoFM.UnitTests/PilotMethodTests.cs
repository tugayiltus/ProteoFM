using System.Text.Json;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.UnitTests;

/// <summary>
/// The figures are worked out by hand. The period has 90 days, so the test part begins with day 60. Normal days have 19 and
/// 21 in turn: the mean is 20 and the deviation 1. The day before a failure has 30, so the warning line is 25.
/// </summary>
public sealed class PilotMethodTests
{
    private const int Days = 90;
    private const int Split = 60;
    private const int Day = 24;
    private const double BeforeFailure = 30;

    private static readonly DateOnly From = new(2026, 1, 1);
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly int[] LearningFailures = [15, 30, 45];
    private static readonly PilotLimit Above28 = new(Start.AddYears(-1), LimitOperator.Above, null, 28);

    private readonly PilotHour[] _hours =
        [.. Enumerable.Range(0, Days * Day).Select(hour => Steady(hour / Day % 2 == 0 ? 19 : 21))];

    private readonly List<PilotStop> _stops = [];

    public PilotMethodTests()
    {
        foreach (var day in LearningFailures)
        {
            Fill(day - 1, BeforeFailure);
            Fail(day);
        }

        // The first failure of the test part comes with a sign, the second one without. Day 61 looks like a sign.
        Fill(61, BeforeFailure);
        Fill(69, BeforeFailure);
        Fail(70);
        Fail(85);
    }

    [Fact]
    public void ThePatternIsTheDayBeforeFailuresAgainstTheNormalDays()
    {
        var result = Judge();

        // Days 0 to 7, 16 to 22, 31 to 37 and 46 to 59 are away from failures.
        Assert.Equal((3, 2, 36), (result.LearningFailures, result.TestFailures, result.NormalPeriods));
        Assert.Equal(new PilotPattern(20, 1, 30, 25), result.Pattern);
        Assert.Equal(Start.AddDays(Split), result.SplitAt);
        Assert.Empty(result.Shortages);
        Assert.Equal(RiskConfidence.Low, result.Confidence);
    }

    [Fact]
    public void TheModelIsScoredWithFalseAlarmsMissedFailuresAndLeadTime()
    {
        var model = Judge().Model;

        // 14 hours with 30 and 10 with 19 are the first mean above 25, so 10 of 24 hours are left before day 70.
        // Of 720 hours 48 are stopped, 2 are the moment of a failure, and three times 11 have too few values behind them.
        Assert.Equal(new PilotScore(2, 1, 1, 0, 1, 1.1303, 0, 10, 10, 637), model);
    }

    [Fact]
    public void TheFixedLimitIsScoredApartOnTheSamePart()
    {
        var result = Judge(Above28);

        // It needs no day of values: it warns after the first hour of days 61 and 69.
        Assert.Equal(new PilotScore(2, 1, 1, 0, 1, 1.0746, 0, 23, 23, 670), result.Limit);
        Assert.Equal(Judge().Model, result.Model);
    }

    [Fact]
    public void AnAlarmOfTheLimitIsNoSuccessOfTheModel()
    {
        foreach (var day in LearningFailures)
        {
            Fill(day - 1, 20);
        }

        var result = Judge(Above28);

        Assert.Null(result.Model);
        Assert.Null(result.Pattern);
        Assert.Equal(PilotReason.NoDifference, result.ModelReason);
        Assert.Equal((1, 1), (result.Limit!.Found, result.Limit.Missed));
    }

    [Fact]
    public void TheMedianOfTheLeadTimesStandsBesideTheShortest()
    {
        for (var hour = (84 * Day) + 12; hour < 85 * Day; hour++)
        {
            _hours[hour] = Steady(BeforeFailure);
        }

        var result = Judge(Above28);

        // The limit warns 23 hours and 11 hours before. The mean of the last day only reaches 24.5.
        Assert.Equal((2, 0, 11d, 17d), (
            result.Limit!.Found, result.Limit.Missed, result.Limit.ShortestLeadHours, result.Limit.MedianLeadHours));
        Assert.Equal((1, 1), (result.Model!.Found, result.Model.Missed));
    }

    [Fact]
    public void NoValueFromTheStartOfAFailureOnEntersAnything()
    {
        var before = Judge(Above28);
        foreach (var stop in _stops.ToList())
        {
            // The failure begins inside the first hour of its day, and the machine sends nonsense until the repair ends.
            _stops[_stops.IndexOf(stop)] = stop with { StartedAt = stop.StartedAt.AddMinutes(30) };
            Fill((int)(stop.StartedAt - Start).TotalDays, 1000);
        }

        var after = Judge(Above28);

        Assert.Equal(before.Pattern, after.Pattern);
        Assert.Equal(before.NormalPeriods, after.NormalPeriods);
        Assert.Equal((1, 1, 1), (after.Model!.Found, after.Model.Missed, after.Model.FalseAlarms));
        Assert.Equal(10.5, after.Model.ShortestLeadHours);
    }

    [Fact]
    public void TheRepairBelongsToTheFailureAndASecondOneInsideItIsTheSame()
    {
        _stops[0] = _stops[0] with { NormalFrom = Start.AddDays(18) };
        _stops.Add(new(true, Start.AddDays(17), Start.AddDays(17).AddHours(2)));
        Fill(16, 1000);
        Fill(17, 1000);

        var result = Judge();

        Assert.Equal((3, 34), (result.LearningFailures, result.NormalPeriods));
        Assert.Equal(20, result.Pattern!.NormalMean);
        Assert.Equal(30, result.Pattern.BeforeFailureMean);
    }

    [Fact]
    public void PlannedMaintenanceIsNeitherAFailureNorNormal()
    {
        _stops.Add(new(false, Start.AddDays(2), Start.AddDays(4)));
        Fill(2, 1000);
        Fill(3, 1000);

        var result = Judge();

        Assert.Equal((3, 34), (result.LearningFailures, result.NormalPeriods));
        Assert.Equal(20, result.Pattern!.NormalMean);
    }

    [Fact]
    public void AFailureAtTheFirstMomentOfTheTestPartTeachesNothing()
    {
        Fill(Split - 1, 21);
        Fail(Split);

        var result = Judge();

        Assert.Equal((3, 3), (result.LearningFailures, result.TestFailures));
        Assert.Equal(new PilotPattern(20, 1, 30, 25), result.Pattern);

        // Nothing of the test part lies before it, so nobody can say whether it would have been found.
        Assert.Equal((1, 1, 1), (result.Model!.Found, result.Model.Missed, result.Model.Unseen));
    }

    [Fact]
    public void AFailureInTheLastHourOfTheLearningPartIsNotTested()
    {
        _stops.Add(new(true, Start.AddDays(Split).AddHours(-1), Start.AddDays(Split)));

        var result = Judge();

        Assert.Equal((4, 2), (result.LearningFailures, result.TestFailures));
    }

    [Fact]
    public void ValuesOfTheTestPartDoNotChangeWhatWasLearned()
    {
        var before = Judge().Pattern;
        for (var day = Split; day < Days; day++)
        {
            Fill(day, 500);
        }

        Assert.Equal(before, Judge().Pattern);
    }

    [Fact]
    public void WithoutEnoughFailuresThereIsOnlyWhatIsMissing()
    {
        _stops.RemoveAt(0);

        var result = Judge(Above28);

        Assert.Equal(new PilotShortage(PilotNeed.LearningFailures, 2, 3), Assert.Single(result.Shortages));
        Assert.Equal(RiskConfidence.Insufficient, result.Confidence);
        Assert.True(result is { Pattern: null, Model: null, Limit: null });
        Assert.Equal(
            (PilotReason.ShortHistory, PilotReason.ShortHistory), (result.ModelReason, result.LimitReason));
    }

    [Fact]
    public void AWindowWithAGapOfMoreThanHalfADayIsUnknown()
    {
        Silence(14 * Day, 12);
        Assert.Equal(3, Judge().LearningFailures);

        Silence(14 * Day, 13);
        var result = Judge();

        Assert.Equal(new PilotShortage(PilotNeed.LearningFailures, 2, 3), Assert.Single(result.Shortages));

        // 2,040 of 2,160 hours are no stop, and 13 of them have no value.
        Assert.Equal((99.3627, 100d, 13, 1), (
            result.Signal.CoveragePercent, result.Signal.TestCoveragePercent, result.Signal.HoursWithoutValues,
            result.Signal.Gaps));
        Assert.Equal(
            new PilotGap(Start.AddDays(14), Start.AddDays(14).AddHours(13)), Assert.Single(result.Signal.LongestGaps));
    }

    [Fact]
    public void AFailureBehindALongGapIsNeitherFoundNorMissed()
    {
        Fail(78);
        Silence(79 * Day, 6 * Day);

        var model = Judge().Model!;

        Assert.Equal((2, 1, 1, 1), (model.Failures, model.Found, model.Missed, model.Unseen));
    }

    [Fact]
    public void AWarningCloseToTheEndIsUndecided()
    {
        Fill(88, BeforeFailure);

        var model = Judge().Model!;

        Assert.Equal((1, 1), (model.FalseAlarms, model.Undecided));
    }

    [Fact]
    public void AChannelWithoutLimitHasNoResultForIt()
    {
        var result = Judge();

        Assert.Null(result.Limit);
        Assert.Equal(PilotReason.NoLimit, result.LimitReason);
        Assert.NotNull(result.Model);
    }

    [Fact]
    public void ALimitCountsOnlyFromItsBeginning()
    {
        var result = Judge(Above28 with { ValidFrom = Start.AddDays(65) });

        Assert.Equal((1, 0), (result.Limit!.Found, result.Limit.FalseAlarms));
    }

    [Fact]
    public void LittleCoverageGivesNoNumbers()
    {
        for (var day = Split; day < Days; day++)
        {
            Silence(day * Day, 13);
        }

        var result = Judge();

        // 11 of the 24 hours of each day have a value.
        Assert.Contains(new PilotShortage(PilotNeed.Coverage, 45.8333, 50), result.Shortages);
        Assert.Null(result.Model);
    }

    [Fact]
    public void TheSameInputsGiveTheSameResult() =>
        Assert.Equal(JsonSerializer.Serialize(Judge(Above28)), JsonSerializer.Serialize(Judge(Above28)));

    private static PilotHour Steady(double value) => new(value, value, value);

    private PilotResult Judge(params PilotLimit[] limits) =>
        PilotMethod.Judge(new(From, From.AddDays(Days), _hours, _stops, limits));

    private void Fill(int day, double value) => Array.Fill(_hours, Steady(value), day * Day, Day);

    private void Silence(int hour, int count) => Array.Clear(_hours, hour, count);

    /// <summary>The machine stands still and is repaired for the whole day.</summary>
    private void Fail(int day) => _stops.Add(new(true, Start.AddDays(day), Start.AddDays(day + 1)));
}
