using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Reliability;
using Xunit;

namespace ProteoFM.IntegrationTests;

/// <summary>Observations of risks, the health of an asset and the check of the method against the past.</summary>
[Collection(nameof(RunsAlone))]
public sealed class RiskTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Temperature = "temp";
    private const int DaysOfHistory = 29;
    private const string InsertHours =
        """
        INSERT INTO org.samples (tenant_id, channel_id, observed_at, value, quality, received_at)
        SELECT $1, $2, hour, $5::numeric + (extract(hour FROM hour)::int % 2), 'Good', hour
        FROM generate_series($3::timestamptz, $4::timestamptz - interval '1 hour', interval '1 hour') hour
        """;

    private DateTimeOffset Hour => new(Now.UtcDateTime.Date.AddHours(Now.Hour), TimeSpan.Zero);

    [Fact]
    public async Task ASensorFarFromItsPastIsAnObservationWithItsGroundsAndNoProbability()
    {
        var channel = await AddSensorAsync();
        await FillAsync(channel, Hour.AddDays(-DaysOfHistory), Hour.AddDays(-1), 20);
        await FillAsync(channel, Hour.AddDays(-1), Hour, 60);

        await LookAsync();
        await LookAsync();

        var risk = Assert.Single(ItemsOf(await Planner.ReadAsync($"risks?assetId={Pump}")));
        Assert.Equal("ChannelAnomaly", risk.GetProperty("kind").GetString());
        Assert.Equal(RiskMethod.Name, risk.GetProperty("method").GetString());
        Assert.Equal(RiskMethod.Version, risk.GetProperty("methodVersion").GetInt32());
        Assert.Equal(7, risk.GetProperty("horizonDays").GetInt32());
        Assert.Equal("High", risk.GetProperty("confidence").GetString());
        Assert.Equal("InspectAsset", risk.GetProperty("action").GetString());
        Assert.Equal(channel, Assert.Single(risk.GetProperty("sources").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.NotEmpty(risk.GetProperty("factors").EnumerateArray());
        Assert.DoesNotContain("robabilit", risk.ToString(), StringComparison.Ordinal);
        Assert.Equal(risk.ToString(), (await Planner.ReadAsync($"risks/{IdOf(risk)}")).ToString());

        // One sign that rests on much data is enough for it.
        Assert.Equal("Poor", await HealthAsync());

        Assert.Single(ItemsOf(await Planner.ReadAsync(
            $"risks?facilityId={Organization.FacilityId}&kind=ChannelAnomaly&confidence=High&isOpen=true")));
        Assert.Empty(ItemsOf(await Planner.ReadAsync("risks?kind=FailureTrend")));
        Assert.Empty(ItemsOf(await Planner.ReadAsync("risks?confidence=Low")));
    }

    [Fact]
    public async Task ASilentSensorIsUnknownAndNeverNormal()
    {
        var channel = await AddSensorAsync();
        await FillAsync(channel, Hour.AddDays(-DaysOfHistory), Hour.AddDays(-1), 20);

        await LookAsync();

        Assert.Empty(ItemsOf(await Planner.ReadAsync("risks")));
        var health = await Planner.ReadAsync($"assets/{Pump}/health");
        Assert.Equal("Unknown", health.GetProperty("state").GetString());
        Assert.Contains("SensorGap", health.ToString(), StringComparison.Ordinal);
        Assert.Contains("HoursWithoutValues", health.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASilentSensorDoesNotEndAnObservationButANormalOneDoes()
    {
        var channel = await AddSensorAsync();
        await FillAsync(channel, Hour.AddDays(-DaysOfHistory), Hour.AddDays(-1), 20);
        await FillAsync(channel, Hour.AddDays(-1), Hour, 60);
        await LookAsync();

        await GoToAsync(Now.AddDays(2));
        await LookAsync();

        var open = Assert.Single(ItemsOf(await Planner.ReadAsync("risks?isOpen=true")));
        Assert.Equal("Low", open.GetProperty("confidence").GetString());
        Assert.Contains("HoursWithoutValues", open.ToString(), StringComparison.Ordinal);

        await FillAsync(channel, Hour.AddDays(-2), Hour.AddDays(2), 20);
        await GoToAsync(Now.AddDays(2));
        await LookAsync();

        Assert.Empty(ItemsOf(await Planner.ReadAsync("risks?isOpen=true")));
        Assert.Single(ItemsOf(await Planner.ReadAsync("risks?isOpen=false")));
    }

    [Fact]
    public async Task WithTooLittleDataThereIsNoResult()
    {
        await StopAsync(Now.AddDays(-2));

        await LookAsync();

        Assert.Empty(ItemsOf(await Planner.ReadAsync("risks")));
        Assert.Equal("Unknown", await HealthAsync());
        var review = await Planner.ReadAsync($"assets/{Pump}/risk-review");
        Assert.All(review.GetProperty("results").EnumerateArray(), result =>
        {
            Assert.False(result.GetProperty("isSampleSufficient").GetBoolean());
            Assert.Equal(result.GetProperty("checks").GetInt32(), result.GetProperty("checksWithoutData").GetInt32());
        });
    }

    [Fact]
    public async Task TheCheckAgainstThePastDoesNotSeeWhatWasEnteredLater()
    {
        // All of it happened long ago, but nobody knew it before today.
        foreach (var day in new[] { -300, -100, -80, -60, -40, -20 })
        {
            await StopAsync(Now.AddDays(day));
        }

        await LookAsync();
        Assert.Single(ItemsOf(await Planner.ReadAsync("risks?kind=FailureTrend")));

        var trend = await TrendReviewAsync(Today.AddDays(-90), Today.AddDays(-1));

        Assert.Equal(0, trend.GetProperty("hits").GetInt32() + trend.GetProperty("falseAlarms").GetInt32());
        Assert.Equal(trend.GetProperty("checks").GetInt32(), trend.GetProperty("checksWithoutData").GetInt32());
        Assert.Equal(4, trend.GetProperty("failures").GetInt32());
        Assert.Equal(4, trend.GetProperty("failuresWithoutData").GetInt32());
        Assert.Equal(0, trend.GetProperty("missedFailures").GetInt32());
    }

    [Fact]
    public async Task ThePeriodOfTheCheckHasLimits()
    {
        foreach (var query in new[] { "from=2020-01-01", $"to={Text(Today.AddDays(1))}", "from=2026-12-02&to=2026-12-01" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await Planner.GetAsync($"assets/{Pump}/risk-review?{query}")).Status);
        }
    }

    [Fact]
    public async Task ASensitiveRepairIsNeverCounted()
    {
        await StopAsync(Now.AddDays(-300));
        for (var number = 0; number < 4; number++)
        {
            await AddRepairAsync();
        }

        await LookAsync();
        Assert.Single(ItemsOf(await Planner.ReadAsync("risks")));
        Assert.Empty(ItemsOf(await Technician.ReadAsync("risks")));

        await Organization.ExecuteAsync(
            "UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", Category);
        await GoToAsync(Now.AddDays(1));
        await LookAsync();

        Assert.Empty(ItemsOf(await Planner.ReadAsync("risks?isOpen=true")));
    }

    [Fact]
    public async Task APersonOfAnotherSiteSeesNothing()
    {
        var channel = await AddSensorAsync();
        await FillAsync(channel, Hour.AddDays(-DaysOfHistory), Hour.AddDays(-1), 20);
        await FillAsync(channel, Hour.AddDays(-1), Hour, 60);
        await LookAsync();
        var risk = IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync("risks"))));
        var far = await SignInFarAsync();

        Assert.Empty(ItemsOf(await far.ReadAsync("risks")));
        foreach (var path in new[] { $"risks/{risk}", $"assets/{Pump}/health", $"assets/{Pump}/risk-review" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await far.GetAsync(path)).Status);
        }

        Assert.Equal(
            HttpStatusCode.Forbidden, (await Technician.GetAsync($"assets/{Pump}/risk-review")).Status);
    }

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    private async Task<OrganizationClient> SignInFarAsync()
    {
        var site = (await Admin.PostAsync(
            "locations", new { kind = "Facility", code = "FAR", name = "Far", timeZone = "UTC" })).Id;
        var person = await SignInAsync("far-planner", Role.Requester);
        await Organization.GrantAsync(person.Member, site, Role.Planner);
        return person.Client;
    }

    private async Task<Guid> AddSensorAsync()
    {
        var meter = await AddMeterAsync("Gauge", Celsius);
        return await AddChannelAsync(ChannelOf(meter, Temperature, "Temperature", Celsius));
    }

    private Task<object?> FillAsync(Guid channel, DateTimeOffset from, DateTimeOffset until, int value) =>
        Organization.ExecuteAsync(InsertHours, Organization.Id, channel, from, until, value);

    private async Task StopAsync(DateTimeOffset start)
    {
        var answer = await Technician.PostAsync($"assets/{Pump}/downtimes", new
        {
            isPlanned = false,
            startedAt = start,
            endedAt = start.AddHours(1),
            reason = "The bearing is hot.",
        });
        Assert.True(answer.Status == HttpStatusCode.Created, $"{answer.Status} {answer.Body}");
    }

    private async Task AddRepairAsync()
    {
        var created = await Planner.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = await TypeOfAsync("corrective"),
            categoryId = Category,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assetId = Pump,
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
    }

    private async Task<string?> HealthAsync() =>
        (await Planner.ReadAsync($"assets/{Pump}/health")).GetProperty("state").GetString();

    private async Task<JsonElement> TrendReviewAsync(DateOnly from, DateOnly to) =>
        (await Planner.ReadAsync($"assets/{Pump}/risk-review?from={Text(from)}&to={Text(to)}"))
            .GetProperty("results").EnumerateArray()
            .Single(row => row.GetProperty("kind").GetString() == "FailureTrend");

    /// <summary>A run ends after a full batch, and the assets of the other tests are due as well.</summary>
    private async Task LookAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<RiskSweep>().RunAsync(Token) > 0)
        {
        }
    }
}
