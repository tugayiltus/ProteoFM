using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What an asset shows about its channels and its machine, by the rights of the reader (WB7).</summary>
public sealed class AssetSignalTests(DatabaseFixture database) : MachineTestBase(database)
{
    private const int Hour = 3600;
    private const int HoursOfAWeek = 7 * 24;

    private static string SignalsOf(Guid asset) => $"assets/{asset}/signals";

    [Fact]
    public async Task AnAssetShowsItsChannelsWithTheirLastValueAndTheOpenEvents()
    {
        var key = await SetUpAsync();
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "main"));
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "part", isSubmeter: true));
        await StoreAsync(
            await ConnectAsync(), SampleOf("main", Now.AddMinutes(-15), 100), SampleOf("main", Now, 101, quality: "Bad"));
        await ReviewsAsync(
            key, Opened("m1", Now.AddMinutes(-30)), Opened("m2", Now.AddMinutes(-20), "W1", kind: "Warning"),
            Opened("m3", Now.AddMinutes(-20), "W2", kind: "Warning"), Ended("m4", Now.AddMinutes(-10), "W2"));

        var signals = await Technician.ReadAsync(SignalsOf(Pump));

        var channels = signals.GetProperty("channels").EnumerateArray().ToList();
        Assert.Equal(["Channel main", "Channel part"], channels.Select(row => TextOf(row.GetProperty("channel"), "name")));
        Assert.Equal(
            (101m, KilowattHour, "Bad"),
            (channels[0].GetProperty("lastValue").GetDecimal(), TextOf(channels[0], "unit"), TextOf(channels[0], "lastQuality")));
        Assert.Equal(
            [false, true], channels.Select(row => row.GetProperty("channel").GetProperty("isSilent").GetBoolean()));
        Assert.Equal(
            [false, true], channels.Select(row => row.GetProperty("channel").GetProperty("isSubmeter").GetBoolean()));
        Assert.True(IsEmpty(channels[1], "lastValue"));
        var alarms = signals.GetProperty("openAlarms").EnumerateArray().ToList();
        Assert.Equal(["W1", StopCode], alarms.Select(row => TextOf(row, "code")));
        Assert.Equal(2, signals.GetProperty("openAlarmCount").GetInt32());
        Assert.True(IsEmpty(alarms[0], "meaning"));
        Assert.Equal(Meaning, TextOf(alarms[1], "meaning"));
    }

    [Fact]
    public async Task AValueThatAPersonReadHasTheUnitOfTheMeterAndNoQuality()
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ManualOf(meter));
        await RecordAsync(meter, 42, unit: KilowattHour);

        var row = Assert.Single(
            (await Planner.ReadAsync(SignalsOf(Pump))).GetProperty("channels").EnumerateArray());

        Assert.Equal((42m, KilowattHour), (row.GetProperty("lastValue").GetDecimal(), TextOf(row, "unit")));
        Assert.True(IsEmpty(row, "lastQuality"));
    }

    [Fact]
    public async Task ASubmeterShowsItsUseOfSevenDaysAndNamesItsGap()
    {
        await AddHourlyAsync("main", isSubmeter: false);
        var broken = await AddHourlyAsync("broken", isSubmeter: true);
        var empty = await AddHourlyAsync("empty", isSubmeter: true);
        var full = await AddHourlyAsync("full", isSubmeter: true);
        var key = await ConnectAsync();
        var start = Now.AddDays(-7);
        foreach (var channel in new[] { "main", "full" })
        {
            await StoreHourlyAsync(key, channel, start, Counting(100, HoursOfAWeek + 1));
        }

        // Ten hours are known, then the counter goes on unseen, and the last ten hours are known again.
        await StoreHourlyAsync(key, "broken", start, Counting(100, 11));
        await StoreHourlyAsync(key, "broken", Now.AddHours(-10), Counting(150, 11));

        var submeters = (await ReadSubmetersAsync()).ToDictionary(row => row.GetProperty("id").GetGuid());

        // The main meter is no submeter, and a submeter without a value has no use instead of zero.
        Assert.Equal(3, submeters.Count);
        Assert.Equal((20m, 40m, (HoursOfAWeek - 20L) * Hour, false), SumOf(submeters[broken]));
        Assert.Equal((null, 0m, (long)HoursOfAWeek * Hour, false), SumOf(submeters[empty]));
        Assert.Equal((HoursOfAWeek, 0m, 0L, true), SumOf(submeters[full]));
        Assert.All(submeters.Values, row => Assert.Equal(KilowattHour, TextOf(row, "unit")));
        Assert.All(submeters.Values, row => Assert.False(string.IsNullOrEmpty(TextOf(row, "name"))));
    }

    [Fact]
    public async Task TheUseOfASubmeterLeavesOutWhatIsOlderThanSevenDaysAndWhatAnotherAssetCounts()
    {
        await AddHourlyAsync("part", isSubmeter: true);
        await AddChannelAsync(ChannelOf(
            await AddEnergyMeterAsync(await AddAssetAsync("P-2")), "other", expected: Hour, isSubmeter: true));
        await StoreHourlyAsync(await ConnectAsync(), "part", Now.AddDays(-8), Counting(0, HoursOfAWeek + 25));

        var row = Assert.Single(await ReadSubmetersAsync());

        Assert.Equal((HoursOfAWeek, 0m, 0L, true), SumOf(row));
    }

    [Fact]
    public async Task AReaderWithoutTheKindOfWorkSeesTheAlarmAndNotTheWork()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now));
        Assert.False(IsEmpty(await OpenAlarmAsync(), "work"));
        await MakeSensitiveAsync(Category, await CreateTeamAsync());

        var alarm = Assert.Single(
            (await Technician.ReadAsync(SignalsOf(Pump))).GetProperty("openAlarms").EnumerateArray());

        Assert.True(IsEmpty(alarm, "work"));
        Assert.False(IsEmpty(alarm, "downtimeId"));
    }

    [Fact]
    public async Task WhoeverMayNotSeeAssetsSeesNoSignals()
    {
        var requester = await SignInAsync("requester", Role.Requester);

        Assert.Equal(NotAllowed, (await requester.Client.GetAsync(SignalsOf(Pump))).Refusal);
        Assert.Equal(NotAllowed, (await requester.Client.GetAsync("machine-events")).Refusal);
        Assert.Equal(NotAllowed, (await requester.Client.GetAsync("machine-devices")).Refusal);
    }

    private static decimal[] Counting(decimal first, int count) => [.. Enumerable.Range(0, count).Select(step => first + step)];

    private static (decimal? Use, decimal UseInGaps, long GapSeconds, bool IsComplete) SumOf(JsonElement submeter) => (
        NumberOf(submeter, "use"), submeter.GetProperty("useInGaps").GetDecimal(), submeter.GetProperty("gapSeconds").GetInt64(),
        submeter.GetProperty("isComplete").GetBoolean());

    /// <returns>The meter.</returns>
    private async Task<Guid> AddHourlyAsync(string key, bool isSubmeter)
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ChannelOf(meter, key, expected: Hour, isSubmeter: isSubmeter));
        return meter;
    }

    private async Task<List<JsonElement>> ReadSubmetersAsync() =>
        [.. (await Technician.ReadAsync(SignalsOf(Pump))).GetProperty("submeters").EnumerateArray()];
}
