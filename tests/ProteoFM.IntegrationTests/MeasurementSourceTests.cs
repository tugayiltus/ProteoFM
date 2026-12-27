using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class MeasurementSourceTests(DatabaseFixture database) : MeasurementTestBase(database)
{
    private static readonly SentReading Message = new("plant", "sample-1");
    private static readonly (HttpStatusCode, string) Differs = (HttpStatusCode.Conflict, "measurement.reading_differs");

    [Fact]
    public async Task TheSameMessageIsAnsweredWithTheStoredReading()
    {
        var measurement = await AddLimitedAsync();
        var at = Now;
        var first = await MeasureAsync(measurement, 251, at, source: Message);
        await MeasureAsync(measurement, 230);

        var again = await MeasureAsync(measurement, 251, at, source: Message);

        Assert.False(first.GetProperty("isRepeated").GetBoolean());
        Assert.True(again.GetProperty("isRepeated").GetBoolean());
        Assert.Equal(ReadingOf(first), ReadingOf(again));
        Assert.Equal(2, (await ReadingsAsync(measurement)).Count);
        Assert.False(IsOpen(Assert.Single(await AlarmsAsync(measurement))));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task TheSameNameWithAnotherValueOrTimeIsRefused()
    {
        var measurement = await AddLimitedAsync();
        var at = Now;
        await MeasureAsync(measurement, 230, at, source: Message);

        Assert.Equal(Differs, (await SendAsync(measurement, 251, at, source: Message)).Refusal);
        Assert.Equal(Differs, (await SendAsync(measurement, 230, at.AddMinutes(-1), source: Message)).Refusal);

        Assert.Single(await ReadingsAsync(measurement));
        Assert.Empty(await AlarmsAsync(measurement));
    }

    [Fact]
    public async Task TwoRequestsAtTheSameMomentStoreOneReading()
    {
        var measurement = await AddLimitedAsync();
        var at = Now;

        var answers = await Task.WhenAll(
            SendAsync(measurement, 251, at, source: Message), SendAsync(measurement, 251, at, source: Message));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal(ReadingOf(answers[0].Body), ReadingOf(answers[1].Body));
        Assert.Single(answers, answer => answer.Body.GetProperty("isRepeated").GetBoolean());
        Assert.Single(await ReadingsAsync(measurement));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task TheSameNameAtAnotherSiteIsAnotherReadingAndNobodyLearnsOfIt()
    {
        var site = await Admin.AddFacilityAsync("NORTH");
        var team = (await Admin.PostAsync("teams", new { facilityId = site, name = "North" })).Id;
        var terms = VoltageTerms();
        var there = await AddMeasurementAsync(
            terms with { Reading = terms.Reading with { ReadingTeamId = team } }, asset: await AddAssetAsync("P-2", site));
        var here = await AddMeasurementAsync();
        var at = Now;
        var hidden = await SendAsync(there, 240, at, source: Message, person: Planner);
        Assert.Equal(HttpStatusCode.OK, hidden.Status);

        var own = await SendAsync(here, 230, at, source: Message);

        Assert.Equal(HttpStatusCode.OK, own.Status);
        Assert.False(own.Body.GetProperty("isRepeated").GetBoolean());
        Assert.NotEqual(ReadingOf(hidden.Body), ReadingOf(own.Body));
        Assert.Equal(NotFound, (await SendAsync(there, 240, at, source: Message)).Refusal);
        Assert.Equal(NotFound, (await SendAsync(there, 999, at, source: Message)).Refusal);
    }

    [Fact]
    public async Task AMessageForACounterCountsOnceToo()
    {
        var meter = await AddMeterAsync();
        var rule = await AddRuleAsync(meter, "Above", Rule(1000));
        var at = Now;

        foreach (var _ in Enumerable.Range(0, 2))
        {
            Assert.Equal(HttpStatusCode.OK, (await CountAsync(meter, 1001, at)).Status);
        }

        Assert.Equal(Differs, (await CountAsync(meter, 1002, at)).Refusal);
        Assert.Single(await HistoryAsync(meter));
        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task ACounterAndAMeasurementAreNotReadThroughThePathOfTheOther()
    {
        var measurement = await AddLimitedAsync();
        var meter = await AddMeterAsync();

        Assert.Equal(NotFound, (await Planner.GetAsync($"meters/{measurement}")).Refusal);
        Assert.Equal(NotFound, (await ReadingAsync(measurement, 251, unit: Volt)).Refusal);
        Assert.Equal(NotFound, (await Planner.GetAsync($"measurements/{meter}")).Refusal);
        Assert.Equal(NotFound, (await SendAsync(meter, 5, unit: Hours)).Refusal);
        Assert.Equal(meter, Assert.Single(ItemsOf(await Planner.ReadAsync("meters"))).GetProperty("id").GetGuid());
        Assert.Equal(
            measurement, Assert.Single(ItemsOf(await Planner.ReadAsync("measurements"))).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task AMessageNamesItsOriginItsIdentifierAndItsTime()
    {
        var measurement = await AddMeasurementAsync();

        var refused = await SendAsync(measurement, 230, source: new SentReading("plant", ""));

        Assert.Equal("required", CodeOf(refused, "externalId"));
        Assert.Equal("required", CodeOf(refused, "observedAt"));
    }

    private Task<Answer> CountAsync(Guid meter, decimal value, DateTimeOffset at) => Technician.PostAsync(
        $"meters/{meter}/readings",
        new { value, unit = Hours, observedAt = at, origin = Message.Origin, externalId = Message.ExternalId });
}
