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
        await StoreAsync(
            key, SampleOf(Sensor, change.AddHours(-4), 20, Celsius), SampleOf(Sensor, change.AddHours(-3), 21, Celsius));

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

        Assert.Equal(["UnknownChannel"], OutcomesOf(answer));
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
        Assert.Equal(taken, Assert.Single(answers, row => row.Status != HttpStatusCode.Created).Refusal);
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

    [Theory]
    [InlineData(true, "Stored")]
    [InlineData(false, "UnknownChannel")]
    public async Task ASensorThatLeftOpensNoTimeInWhichItsChannelWasOff(bool isMomentKnown, string before)
    {
        var channel = await AddSensorAsync(Pump);
        var key = await ConnectAsync();
        var off = Now;
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: false)).Status);
        if (!isMomentKnown)
        {
            // Channels that were off before the moment was kept have none.
            await Organization.ExecuteAsync("UPDATE org.channels SET deactivated_at = NULL WHERE id = $1", channel);
        }

        await GoToAsync(off.AddHours(3));
        NewValue[] late = [new(off.AddMinutes(-1), before), new(off, "UnknownChannel"), new(off.AddHours(1), "UnknownChannel")];
        Assert.Equal(["UnknownChannel", "UnknownChannel", "UnknownChannel"], await PushLateAsync(key, late));

        await MoveAsync(channel, Now);

        Assert.Equal(late.Select(row => row.Outcome), await PushLateAsync(key, late));
    }

    [Fact]
    public async Task ASensorThatWasOnUntilItLeftStillBringsItsLateValues()
    {
        var channel = await AddSensorAsync(Pump);
        var key = await ConnectAsync();
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: false)).Status);
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: true)).Status);
        await GoToAsync(Now.AddHours(3));
        await MoveAsync(channel, Now);

        NewValue[] late = [new(Now.AddMinutes(-1), "Stored"), new(Now, "UnknownChannel")];
        Assert.Equal(late.Select(row => row.Outcome), await PushLateAsync(key, late));
    }

    [Fact]
    public async Task ATimeInWhichTheChannelWasOffIsNoGapButTheSumIsNotComplete()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Sensor));
        var (off, today) = (Now, Today);
        await StoreAsync(
            await ConnectAsync(), SampleOf(Sensor, off.AddMinutes(-15), 500), SampleOf(Sensor, off, 510));
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: false)).Status);
        var before = await SeriesAsync($"channels/{channel}", today.AddDays(-1), today.AddDays(1));

        await GoToAsync(off.AddHours(5));
        var after = await SeriesAsync($"channels/{channel}", today.AddDays(-1), today.AddDays(1));

        Assert.Equal(10m, NumberOf(after, "use"));
        Assert.Equal(before.GetProperty("gapSeconds").GetInt64(), after.GetProperty("gapSeconds").GetInt64());
        Assert.Equal(off, Assert.Single(after.GetProperty("sources").EnumerateArray()).GetProperty("endAt").GetDateTimeOffset());

        // A day that lies wholly in that time has no gap and no figure.
        await GoToAsync(off.AddDays(3));
        var later = await SeriesAsync($"channels/{channel}", today.AddDays(2));
        Assert.Null(NumberOf(later, "use"));
        Assert.Equal(0, later.GetProperty("gapSeconds").GetInt64());
        Assert.False(later.GetProperty("isComplete").GetBoolean());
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
        var north = await AddFarMeterAsync(await Admin.AddFacilityAsync("NORTH"), Celsius, "Gauge");
        await AddChannelAsync(BodyOf(north, Now));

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

    private async Task<string?[]> PushLateAsync(string key, NewValue[] values) =>
        OutcomesOf(await PushAsync(key, [.. values.Select(row => SampleOf(Sensor, row.At, 20, Celsius))]));

    /// <param name="At">The time of the value.</param>
    /// <param name="Outcome">What has to become of it.</param>
    private sealed record NewValue(DateTimeOffset At, string Outcome);

    /// <summary>The oldest first.</summary>
    private async Task<IReadOnlyList<string>> ValuesAsync(Guid channel) =>
    [
        .. ItemsOf(await Planner.ReadAsync($"channels/{channel}/samples")).Reverse()
            .Select(row => $"{row.GetProperty("value").GetDecimal():0.##}"),
    ];
}
