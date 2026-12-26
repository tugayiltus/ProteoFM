using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due meters of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class MeterSweepTests(DatabaseFixture database) : MeterTestBase(database)
{
    [Fact]
    public async Task AnOverdueReadingIsAskedForOnce()
    {
        var meter = await AddMeterAsync(nextAt: Now.AddDays(1));
        await AskForReadingsAsync();
        Assert.Empty(await ReadingWorkAsync(meter));

        await GoToAsync(Now.AddDays(1).AddMinutes(1));
        await Task.WhenAll(AskForReadingsAsync(), AskForReadingsAsync());
        await AskForReadingsAsync();

        var work = Assert.Single(await ReadingWorkAsync(meter));
        Assert.Equal("Read the meter of the pump", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "title"));
        var details = await ReadMeterAsync(meter);
        Assert.True(MeterOf(details).GetProperty("isOverdue").GetBoolean());
        Assert.Equal(work, details.GetProperty("readingWork").GetProperty("id").GetGuid());

        await RecordAsync(meter, 40, work: work);
        Assert.False(MeterOf(await ReadMeterAsync(meter)).GetProperty("isOverdue").GetBoolean());

        await GoToAsync(Now.AddDays(Interval).AddMinutes(1));
        await AskForReadingsAsync();
        Assert.Equal(2, (await ReadingWorkAsync(meter)).Count);
    }

    [Fact]
    public async Task ALateReadingDoesNotAnswerTheQuestionForAPresentOne()
    {
        var meter = await AddMeterAsync(nextAt: Now);
        await AskForReadingsAsync();

        await RecordAsync(meter, 5, Now.AddDays(-Interval - 1));
        await AskForReadingsAsync();

        Assert.Single(await ReadingWorkAsync(meter));
        var details = await ReadMeterAsync(meter);
        Assert.True(MeterOf(details).GetProperty("isOverdue").GetBoolean());
        Assert.NotEqual(System.Text.Json.JsonValueKind.Null, details.GetProperty("readingWork").ValueKind);
    }

    [Fact]
    public async Task FinishedReadingWorkKeepsThePeriodOfUse()
    {
        var meter = await AddMeterAsync(nextAt: Now);
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(30_000, startValue: 0));
        await AskForReadingsAsync();
        var reading = Assert.Single(await ReadingWorkAsync(meter));

        await RecordAsync(meter, 29_999, work: reading);
        await FinishAsync(reading);

        var use = (await ReadRuleAsync(meter, rule)).GetProperty("use");
        Assert.Equal(0, use.GetProperty("lastValue").GetDecimal());
        Assert.Equal(30_000, use.GetProperty("target").GetDecimal());
        Assert.Empty(await RuleWorkAsync(rule));

        await RecordAsync(meter, 30_001);
        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task AMeterOutOfUseAsksForNothingAndTakesNothing()
    {
        var meter = await AddMeterAsync(nextAt: Now.AddDays(1));
        var stopped = await Planner.PutAsync(
            $"meters/{meter}", new { version = 1, isActive = false, terms = ReadingTerms(nextAt: Now.AddDays(1)) });
        Assert.Equal(HttpStatusCode.OK, stopped.Status);

        await GoToAsync(Now.AddDays(2));
        await AskForReadingsAsync();

        Assert.Empty(await ReadingWorkAsync(meter));
        Assert.Equal((HttpStatusCode.Conflict, "meter.out_of_use"), (await ReadingAsync(meter, 1)).Refusal);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("close")]
    public async Task WorkThatEndsWithoutAReadingIsNotOfferedAndAnotherOneAsksAgain(string end)
    {
        var meter = await AddMeterAsync(nextAt: Now);
        await AskForReadingsAsync();
        var first = Assert.Single(await ReadingWorkAsync(meter));
        if (end == "cancel")
        {
            await ActAsync(Planner, first, "cancel", version => new { version, reason = "Nobody was there." });
        }
        else
        {
            await FinishAsync(first);
        }

        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await ReadMeterAsync(meter)).GetProperty("readingWork").ValueKind);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "meter.wrong_work"), (await ReadingAsync(meter, 5, work: first)).Refusal);

        await GoToAsync(Now.AddHours(1).AddMinutes(1));
        await Task.WhenAll(AskForReadingsAsync(), AskForReadingsAsync());
        var works = await ReadingWorkAsync(meter);
        Assert.Equal(2, works.Count);
        Assert.Equal(works[1], (await ReadMeterAsync(meter)).GetProperty("readingWork").GetProperty("id").GetGuid());

        // Work that goes on is not asked for again, however often the worker looks.
        await GoToAsync(Now.AddHours(1).AddMinutes(1));
        await AskForReadingsAsync();
        Assert.Equal(2, (await ReadingWorkAsync(meter)).Count);
    }

    [Fact]
    public async Task NobodyIsAskedWhenAReadingCameAfterTheWorkWasCancelled()
    {
        var meter = await AddMeterAsync(nextAt: Now);
        await AskForReadingsAsync();
        var work = Assert.Single(await ReadingWorkAsync(meter));
        await ActAsync(Planner, work, "cancel", version => new { version, reason = "Nobody was there." });
        await RecordAsync(meter, 5);

        await GoToAsync(Now.AddHours(2));
        await AskForReadingsAsync();

        Assert.Single(await ReadingWorkAsync(meter));
    }
}
