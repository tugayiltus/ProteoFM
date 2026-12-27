using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class MeasurementLimitTests(DatabaseFixture database) : MeasurementTestBase(database)
{
    [Fact]
    public async Task EveryChangeOfALimitIsANewVersion()
    {
        var measurement = await AddLimitedAsync();
        var start = Now;
        await AddLimitAsync(measurement, new LimitBody(start.AddHours(1), "Outside", 210, 245, MakesWork: false, null, null));

        var versions = ItemsOf(await Planner.ReadAsync($"measurements/{measurement}/limits"));

        Assert.Equal([2, 1], versions.Select(row => row.GetProperty("number").GetInt32()));
        Assert.Equal(["Outside", "Above"], versions.Select(row => TextOf(row, "operator")));
        Assert.Equal(Highest, versions[1].GetProperty("upper").GetDecimal());
        Assert.Equal(1, await PresentLimitAsync(measurement));

        await GoToAsync(start.AddHours(2));
        Assert.Equal(2, await PresentLimitAsync(measurement));
    }

    [Fact]
    public async Task WrongLimitsAreRefusedByField()
    {
        var measurement = await AddMeasurementAsync();

        Assert.Equal("required", CodeOf(await TryAsync(Above(1) with { Upper = null }), "upper"));
        Assert.Equal("measurement.limit_not_used", CodeOf(await TryAsync(Above(1) with { Lower = 0 }), "lower"));
        Assert.Equal(
            "measurement.limit_order", CodeOf(await TryAsync(Above(1) with { Operator = "Outside", Lower = 1 }), "upper"));
        Assert.Equal("meter.value_range", CodeOf(await TryAsync(Above(1.00001m)), "upper"));
        Assert.Equal("required", CodeOf(await TryAsync(Above(1) with { Title = " " }), "title"));
        Assert.Equal("required", CodeOf(await TryAsync(Above(1) with { Priority = null }), "priority"));
        Assert.Equal("measurement.valid_from_range", CodeOf(await TryAsync(Above(1, Now.AddHours(-1))), "validFrom"));
        Assert.Empty(ItemsOf(await Planner.ReadAsync($"measurements/{measurement}/limits")));

        Task<Answer> TryAsync(LimitBody limit) => Planner.PostAsync($"measurements/{measurement}/limits", limit);
    }

    [Fact]
    public async Task ATechnicianMeasuresButChangesNothing()
    {
        var forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
        var measurement = await AddMeasurementAsync();

        await MeasureAsync(measurement, 230);

        Assert.Equal(forbidden, (await Technician.PostAsync($"measurements/{measurement}/limits", Above(1))).Refusal);
        Assert.Equal(
            forbidden,
            (await Technician.PutAsync(
                $"measurements/{measurement}", new { version = 1, isActive = false, terms = VoltageTerms() })).Refusal);
        Assert.Equal(
            forbidden,
            (await Technician.PostAsync(
                "measurements", new { assetId = Pump, kind = Voltage, unit = Volt, terms = VoltageTerms() })).Refusal);
    }

    private async Task<int> PresentLimitAsync(Guid measurement) =>
        (await ReadMeasurementAsync(measurement)).GetProperty("limit").GetProperty("number").GetInt32();
}
