using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class MeterRuleTests(DatabaseFixture database) : MeterTestBase(database)
{
    private const decimal Cycles = 30_000;

    [Fact]
    public async Task ASeriesOverTheLimitMakesOneWork()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(1000, startValue: 0));
        var start = Now.AddHours(-4);

        await RecordAsync(meter, 999, start);
        Assert.Empty(await RuleWorkAsync(rule));
        await RecordAsync(meter, 1000, start.AddHours(1));
        await RecordAsync(meter, 1000, start.AddHours(1));
        await RecordAsync(meter, 1001, start.AddHours(2));

        var work = await Planner.ReadAsync($"work-orders/{Assert.Single(await RuleWorkAsync(rule))}");
        Assert.Equal("Service the pump", TextOf(work, "title"));
        Assert.Equal("High", TextOf(work, "priority"));
        Assert.Equal(1L, await CountWorkAsync());
    }

    [Fact]
    public async Task ASeriesAboveAFixedLimitMakesOneWork()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "Above", Rule(1000));
        var start = Now.AddHours(-4);

        foreach (var (value, hour) in ((decimal, int)[])[(999, 0), (1000, 1), (1000, 1)])
        {
            await RecordAsync(meter, value, start.AddHours(hour));
            Assert.Empty(await RuleWorkAsync(rule));
        }

        await RecordAsync(meter, 1001, start.AddHours(2));
        await RecordAsync(meter, 1002, start.AddHours(3));

        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task ReadingsAtTheSameMomentAndARetryMakeOneWork()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(1000, startValue: 0));
        var at = Now.AddHours(-1);

        var answers = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(number => ReadingAsync(meter, 1001, at, key: $"reading-{number / 2}")));

        Assert.Equal(4, answers.Count(answer => answer.Status == HttpStatusCode.OK));
        Assert.All(
            answers.Where(answer => answer.Status != HttpStatusCode.OK),
            answer => Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), answer.Refusal));
        Assert.Single(await RuleWorkAsync(rule));
        Assert.Equal(1L, await CountWorkAsync());
    }

    [Fact]
    public async Task TheDatabaseRefusesASecondWorkForOneCrossing()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "Above", Rule(10));
        await RecordAsync(meter, 11);
        var other = await CreateWorkAsync();

        var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Organization.ExecuteAsync(
            """
            INSERT INTO org.meter_crossings (tenant_id, id, rule_id, period, reading_id, work_order_id, crossed_at)
            SELECT tenant_id, gen_random_uuid(), rule_id, period, reading_id, $2, now()
            FROM org.meter_crossings WHERE rule_id = $1
            """, rule, other));

        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, error.SqlState);
    }

    [Theory]
    [InlineData("Above", 250, 251)]
    [InlineData("Below", 250, 249)]
    [InlineData("Equal", 249, 250)]
    public async Task ALimitCountsOncePerViolation(string condition, int good, int bad)
    {
        var meter = await AddMeterAsync("Gauge", Celsius);
        var rule = await AddRuleAsync(meter, condition, Rule(250));
        var start = Now.AddHours(-9);

        await RecordAsync(meter, good, start, Celsius);
        Assert.Empty(await RuleWorkAsync(rule));
        await RecordAsync(meter, bad, start.AddHours(1), Celsius);
        await RecordAsync(meter, bad, start.AddHours(2), Celsius);
        var first = Assert.Single(await RuleWorkAsync(rule));

        // The value is good again, but the work still waits for its acceptance.
        await RecordAsync(meter, good, start.AddHours(3), Celsius);
        Assert.NotEqual("Closed", TextOf(await Planner.ReadAsync($"work-orders/{first}"), "status"));

        await RecordAsync(meter, bad, start.AddHours(4), Celsius);
        Assert.Equal(2, (await RuleWorkAsync(rule)).Count);
    }

    [Fact]
    public async Task ALateReadingOverTheLimitMakesNoWork()
    {
        var meter = await AddMeterAsync("Gauge", Celsius);
        var rule = await AddRuleAsync(meter, "Above", Rule(250));
        await RecordAsync(meter, 200, Now.AddHours(-1), Celsius);

        await RecordAsync(meter, 300, Now.AddHours(-2), Celsius);

        Assert.Empty(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task TheRangeOfUseMakesOneMaintenance()
    {
        var meter = await AddMeterAsync(unit: "cycles");
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(Cycles, startValue: 0));

        await RecordAsync(meter, 29_999, Now.AddHours(-3), "cycles");
        Assert.Empty(await RuleWorkAsync(rule));
        Assert.Equal(1, (await ReadRuleAsync(meter, rule)).GetProperty("use").GetProperty("remaining").GetDecimal());

        await RecordAsync(meter, 30_001, Now.AddHours(-2), "cycles");
        await RecordAsync(meter, 30_002, Now.AddHours(-1), "cycles");

        var work = Assert.Single(await RuleWorkAsync(rule));
        Assert.Equal(
            work, (await ReadRuleAsync(meter, rule)).GetProperty("openWork").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task TheNextPeriodBeginsWithTheValueAtTheRealCompletion()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(Cycles, startValue: 0));
        await RecordAsync(meter, 30_001);
        var work = Assert.Single(await RuleWorkAsync(rule));

        await ActAsync(Technician, work, "claim");
        await ActAsync(Technician, work, "start");
        await RecordAsync(meter, 30_400, work: work);
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New oil." });

        // Delivered work waits for its acceptance, so the old period still counts.
        Assert.Equal(30_000, (await ReadRuleAsync(meter, rule)).GetProperty("use").GetProperty("target").GetDecimal());
        Api.Clock.Advance(TimeSpan.FromHours(1));
        await RecordAsync(meter, 30_500);
        await ActAsync(Planner, work, "close");

        var use = (await ReadRuleAsync(meter, rule)).GetProperty("use");
        Assert.Equal(30_400, use.GetProperty("lastValue").GetDecimal());
        Assert.Equal(60_400, use.GetProperty("target").GetDecimal());
        Assert.Equal(29_900, use.GetProperty("remaining").GetDecimal());

        await RecordAsync(meter, 60_399);
        Assert.Single(await RuleWorkAsync(rule));
        await RecordAsync(meter, 60_400);
        Assert.Equal(2, (await RuleWorkAsync(rule)).Count);
    }

    [Fact]
    public async Task WorkThatIsOpenedAgainTakesItsPeriodBack()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(100, startValue: 0));
        await RecordAsync(meter, 100);
        var work = Assert.Single(await RuleWorkAsync(rule));
        await FinishAsync(work);
        Assert.Equal(200, (await ReadRuleAsync(meter, rule)).GetProperty("use").GetProperty("target").GetDecimal());

        await ActAsync(Planner, work, "reopen", version => new { version, reason = "It still leaks." });

        Assert.Equal(100, (await ReadRuleAsync(meter, rule)).GetProperty("use").GetProperty("target").GetDecimal());
        await RecordAsync(meter, 210);
        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task CancelledMaintenancePassesOneIntervalOver()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(100, startValue: 0));
        await RecordAsync(meter, 100);
        var work = Assert.Single(await RuleWorkAsync(rule));
        await ActAsync(Planner, work, "cancel", version => new { version, reason = "Done by the maker." });

        await RecordAsync(meter, 101);
        Assert.Single(await RuleWorkAsync(rule));
        await RecordAsync(meter, 200);
        Assert.Equal(2, (await RuleWorkAsync(rule)).Count);
    }

    [Fact]
    public async Task ANewCounterKeepsTheUseOfTheOldOne()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(1000, startValue: 0));
        await RecordAsync(meter, 900);
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(meter, 0)).Status);

        await RecordAsync(meter, 99);
        Assert.Empty(await RuleWorkAsync(rule));
        var use = (await ReadRuleAsync(meter, rule)).GetProperty("use");
        Assert.Equal(100, use.GetProperty("target").GetDecimal());
        Assert.Equal(1, use.GetProperty("remaining").GetDecimal());

        await RecordAsync(meter, 100);
        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task ACorrectionOverTheLimitCountsAndOneBelowEndsTheViolation()
    {
        var meter = await AddMeterAsync("Gauge", Celsius);
        var rule = await AddRuleAsync(meter, "Above", Rule(250));
        await RecordAsync(meter, 25, Now.AddHours(-1), Celsius);
        var wrong = (await HistoryAsync(meter))[0].GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await CorrectAsync(meter, wrong, 252)).Status);
        Assert.Single(await RuleWorkAsync(rule));

        var line = (await HistoryAsync(meter)).Single(row => row.GetProperty("value").GetDecimal() == 252);
        Assert.Equal(HttpStatusCode.OK, (await CorrectAsync(meter, line.GetProperty("id").GetGuid(), 25)).Status);
        await RecordAsync(meter, 260, unit: Celsius);
        Assert.Equal(2, (await RuleWorkAsync(rule)).Count);
    }

    [Fact]
    public async Task ARuleIsCheckedAtOnceAndStopsWhenItIsOutOfUse()
    {
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 500, Now.AddHours(-1));
        var rule = await AddRuleAsync(meter, "Above", Rule(400));
        Assert.Single(await RuleWorkAsync(rule));

        var terms = Rule(400);
        var stopped = await Planner.PutAsync($"meters/{meter}/rules/{rule}", new { version = 1, isActive = false, terms });
        Assert.Equal(HttpStatusCode.OK, stopped.Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await Planner.PutAsync($"meters/{meter}/rules/{rule}", new { version = 1, isActive = true, terms })).Refusal);
        await RecordAsync(meter, 600);

        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task ARuleByUseNeedsACounterAndAStartNotAboveIt()
    {
        var gauge = await AddMeterAsync("Gauge", Celsius);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "meter.counter_only"),
            (await Planner.PostAsync($"meters/{gauge}/rules", new { condition = "EveryUse", terms = Rule(10, 0) })).Refusal);

        var counter = await AddMeterAsync();
        await RecordAsync(counter, 50);
        Assert.Equal("required", CodeOf(await AddAsync("EveryUse", Rule(10)), "startValue"));
        Assert.Equal("not_supported", CodeOf(await AddAsync("Above", Rule(10, 0)), "startValue"));
        Assert.Equal("meter.start_range", CodeOf(await AddAsync("EveryUse", Rule(10, 51)), "startValue"));
        Assert.Equal("meter.value_range", CodeOf(await AddAsync("EveryUse", Rule(0, 0)), "threshold"));

        Task<Answer> AddAsync(string condition, RuleBody terms) =>
            Planner.PostAsync($"meters/{counter}/rules", new { condition, terms });
    }

    [Fact]
    public async Task ARuleThatGoesOutOfUseKeepsItsTargets()
    {
        var closed = await AddCategoryAsync("Staff matters");
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(closed, Team)).Status);
        var elsewhere = await Admin.PostAsync(
            "teams", new { facilityId = await Admin.AddFacilityAsync("NORTH"), name = "North" });
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "Above", Rule(400));

        var stopped = await ChangeRuleAsync(meter, rule, isActive: false, Rule(500) with
        {
            CategoryId = closed,
            TeamId = elsewhere.Id,
            WorkTypeId = Guid.CreateVersion7(),
        });

        Assert.False(stopped.GetProperty("isActive").GetBoolean());
        Assert.Equal(500, stopped.GetProperty("threshold").GetDecimal());
        Assert.Equal(Category, stopped.GetProperty("category").GetProperty("id").GetGuid());
        Assert.Equal(Team, stopped.GetProperty("team").GetProperty("id").GetGuid());
        Assert.Equal(WorkType, stopped.GetProperty("workType").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ARuleThatComesBackMakesNoSecondWorkWhileTheFirstIsOpen()
    {
        var meter = await AddMeterAsync("Gauge", Celsius);
        var rule = await AddRuleAsync(meter, "Above", Rule(250));
        await RecordAsync(meter, 260, unit: Celsius);
        var first = Assert.Single(await RuleWorkAsync(rule));

        await ChangeRuleAsync(meter, rule, isActive: false, Rule(250));
        await ChangeRuleAsync(meter, rule, isActive: true, Rule(250));
        await RecordAsync(meter, 270, unit: Celsius);
        Assert.Equal([first], await RuleWorkAsync(rule));

        // The work was finished while nobody looked at the value, which is still bad.
        await ChangeRuleAsync(meter, rule, isActive: false, Rule(250));
        await FinishAsync(first);
        await ChangeRuleAsync(meter, rule, isActive: true, Rule(250));
        Assert.Equal(2, (await RuleWorkAsync(rule)).Count);
    }
}
