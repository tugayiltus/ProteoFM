using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A sensor is at one machine for a time, and what it measured there stays there (D8-T).</summary>
public sealed class SensorPlacementTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Sensor = "t-7";

    [Fact]
    public async Task ASampleBelongsToTheMachineOfItsTimeAndNoOldOneMoves()
    {
        var first = await AddSensorAsync(Pump);
        var key = await ConnectAsync();
        var change = Now.AddHours(-2);
        await StoreHourlyAsync(key, Sensor, change.AddHours(-4), 20, 21);

        await MoveAsync(first, change);
        var second = await AddSensorAsync(await AddAssetAsync("P-2"), change);

        Assert.Equal(["20", "21"], await ValuesAsync(first));
        Assert.Empty(await ValuesAsync(second));

        // One late value of the time before the change, one of the moment of the change, and one after it.
        await StoreAsync(
            key, SampleOf(Sensor, change.AddMinutes(-1), 22, Celsius), SampleOf(Sensor, change, 60, Celsius),
            SampleOf(Sensor, change.AddHours(1), 61, Celsius));

        Assert.Equal(["20", "21", "22"], await ValuesAsync(first));
        Assert.Equal(["60", "61"], await ValuesAsync(second));
    }

    [Fact]
    public async Task ASampleOfATimeWithoutAMachineIsRefused()
    {
        var first = await AddSensorAsync(Pump);
        var key = await ConnectAsync();
        await MoveAsync(first, Now.AddHours(-3));
        await AddSensorAsync(await AddAssetAsync("P-2"), Now.AddHours(-1));

        var answer = await PushAsync(key, [SampleOf(Sensor, Now.AddHours(-2), 20, Celsius)]);

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal("UnknownChannel", TextOf(Assert.Single(answer.Body.GetProperty("results").EnumerateArray()), "reason"));
        Assert.Equal(0, await CountSamplesAsync());
    }

    [Fact]
    public async Task TheHistoryNamesTheMachinesWithTheirTimesAndTheReason()
    {
        var other = await AddAssetAsync("P-2");
        var change = Now.AddHours(-1);
        var first = await AddSensorAsync(Pump);
        await MoveAsync(first, change);
        var second = await AddSensorAsync(other, change);

        var details = await ReadChannelAsync(first);

        Assert.False(ChannelIn(details).GetProperty("isActive").GetBoolean());
        Assert.False(details.GetProperty("hidesPlacements").GetBoolean());
        var places = PlacesOf(details);
        Assert.Equal([second, first], places.Select(row => row.GetProperty("channelId").GetGuid()));
        Assert.Equal(
            [other, Pump],
            places.Select(row => row.GetProperty("meter").GetProperty("asset").GetProperty("id").GetGuid()));
        Assert.Equal(change, places[0].GetProperty("installedAt").GetDateTimeOffset());
        Assert.True(IsEmpty(places[0], "removedAt"));
        Assert.Equal(change, places[1].GetProperty("removedAt").GetDateTimeOffset());
        Assert.Equal("It is needed at the other pump.", TextOf(places[1], "reason"));
        Assert.False(string.IsNullOrEmpty(TextOf(places[1], "removedBy")));
    }

    [Fact]
    public async Task ASensorIsAtOneMachineAtATime()
    {
        var other = await AddMeterAsync("Gauge", Celsius, asset: await AddAssetAsync("P-2"));
        var first = await AddSensorAsync(Pump);
        var taken = (HttpStatusCode.Conflict, "channel.exists");

        Assert.Equal(taken, (await Planner.PostAsync("channels", BodyOf(other, null))).Refusal);
        Assert.Equal(taken, (await Planner.PostAsync("channels", BodyOf(other, Now))).Refusal);
        await MoveAsync(first, Now.AddHours(-1));
        Assert.Equal(taken, (await Planner.PostAsync("channels", BodyOf(other, Now.AddHours(-2)))).Refusal);

        // Two people record the sensor at two machines at the same moment.
        var third = await AddMeterAsync("Gauge", Celsius, asset: await AddAssetAsync("P-3"));
        var answers = await Task.WhenAll(
            Planner.PostAsync("channels", BodyOf(other, Now)), Planner.PostAsync("channels", BodyOf(third, Now)));

        Assert.Single(answers, row => row.Status == HttpStatusCode.Created);
        Assert.Single(answers, row => row.Refusal == taken);
    }

    [Fact]
    public async Task ASensorThatLeftDoesNotComeBackToItsOldChannel()
    {
        var channel = await AddSensorAsync(Pump);
        await MoveAsync(channel, Now);

        Assert.Equal((HttpStatusCode.Conflict, "channel.removed"), (await UseChannelAsync(channel, true)).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "channel.removed"), (await RemoveSensorAsync(channel, Now)).Refusal);

        // The same machine can have it again, as a time of its own.
        Assert.NotEqual(channel, await AddSensorAsync(Pump, Now));
    }

    [Fact]
    public async Task TheTimeOfAChangeIsNeverInTheFutureAndNeverBeforeTheSensorCame()
    {
        var channel = await AddSensorAsync(Pump, Now.AddHours(-1));
        var meter = await AddMeterAsync("Gauge", Celsius);
        var byHand = await AddChannelAsync(ManualOf(meter, "Temperature", Celsius));

        Assert.Equal("invalid", CodeOf(await RemoveSensorAsync(channel, Now.AddMinutes(1)), "removedAt"));
        Assert.Equal("invalid", CodeOf(await RemoveSensorAsync(channel, Now.AddHours(-1)), "removedAt"));
        Assert.Equal("required", CodeOf(await RemoveSensorAsync(channel, Now, reason: " "), "reason"));
        Assert.Equal(
            "invalid", CodeOf(await Planner.PostAsync("channels", BodyOf(meter, Now.AddMinutes(1))), "installedAt"));
        Assert.Equal((HttpStatusCode.Conflict, "channel.no_sensor"), (await RemoveSensorAsync(byHand, Now)).Refusal);
    }

    [Fact]
    public async Task OnlyAPlannerOfTheSiteRemovesASensorAndAHiddenMachineIsSaid()
    {
        var channel = await AddSensorAsync(Pump);
        var removal = new { version = 1, removedAt = Now, reason = "Broken." };
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await Technician.PostAsync($"channels/{channel}/remove", removal)).Refusal);
        Assert.Equal(NotFound, (await stranger.PostAsync($"channels/{channel}/remove", removal)).Refusal);

        await MoveAsync(channel, Now);
        await AddSensorAsync(await AddAssetAsync("P-9", await Admin.AddFacilityAsync("NORTH")), Now);

        var seen = await Technician.ReadAsync($"channels/{channel}");
        Assert.Equal(channel, Assert.Single(PlacesOf(seen)).GetProperty("channelId").GetGuid());
        Assert.True(seen.GetProperty("hidesPlacements").GetBoolean());
    }

    private static List<JsonElement> PlacesOf(JsonElement details) =>
        [.. details.GetProperty("placements").EnumerateArray()];

    private static object BodyOf(Guid meter, DateTimeOffset? installedAt) =>
        ChannelOf(meter, Sensor, "Temperature", Celsius, installedAt: installedAt);

    private async Task<Guid> AddSensorAsync(Guid asset, DateTimeOffset? installedAt = null) =>
        await AddChannelAsync(BodyOf(await AddMeterAsync("Gauge", Celsius, asset: asset), installedAt));

    private async Task MoveAsync(Guid channel, DateTimeOffset at)
    {
        var answer = await RemoveSensorAsync(channel, at);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{answer.Status} {answer.Body}");
    }

    /// <summary>The oldest first.</summary>
    private async Task<IReadOnlyList<string>> ValuesAsync(Guid channel) =>
    [
        .. ItemsOf(await Planner.ReadAsync($"channels/{channel}/samples")).Reverse()
            .Select(row => $"{row.GetProperty("value").GetDecimal():0.##}"),
    ];
}
