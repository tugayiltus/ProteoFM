using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Values of a sensor warn the way a reading of a person does (I2-T).</summary>
public sealed class SensorWarningTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Main = "main";

    [Fact]
    public async Task ASensorPastALimitMakesOneAlarmAndOneWorkUntilItIsBack()
    {
        var measurement = await AddLimitedAsync();
        await AddVoltageChannelAsync(measurement, Main);
        var key = await ConnectAsync();

        await SendVoltageAsync(key, 240);
        Assert.Empty(await AlarmsAsync(measurement));

        await SendVoltageAsync(key, 251);
        await SendVoltageAsync(key, 260);
        await SendVoltageAsync(key, 270);

        Assert.True(IsOpen(Assert.Single(await AlarmsAsync(measurement))));
        Assert.Equal(1, await CountWorkAsync());

        await SendVoltageAsync(key, 240);
        Assert.False(IsOpen(Assert.Single(await AlarmsAsync(measurement))));

        await SendVoltageAsync(key, 255);
        Assert.Equal(2, (await AlarmsAsync(measurement)).Count);
    }

    [Fact]
    public async Task ACounterThatPassesARuleMakesItsWorkOnce()
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ChannelOf(meter, Main));
        var rule = await AddRuleAsync(meter, "Above", Rule(1000));
        var key = await ConnectAsync();

        await SendEnergyAsync(key, 990);
        Assert.Empty(await RuleWorkAsync(rule));

        await SendEnergyAsync(key, 1001);
        await SendEnergyAsync(key, 1002);
        await SendEnergyAsync(key, 1003);

        Assert.Single(await RuleWorkAsync(rule));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task MaintenanceByUseComesFromASensorToo()
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ChannelOf(meter, Main));
        var rule = await AddRuleAsync(meter, "EveryUse", Rule(1000, startValue: 0));
        var key = await ConnectAsync();

        await SendEnergyAsync(key, 990);
        await SendEnergyAsync(key, 1000);
        await SendEnergyAsync(key, 1001);

        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task OldSamplesAreKeptAndMakeNoAlarmAndNoWork()
    {
        var measurement = await AddLimitedAsync();
        var channel = await AddVoltageChannelAsync(measurement, Main);
        var key = await ConnectAsync();
        Api.Clock.Advance(TimeSpan.FromHours(5));

        await StoreAsync(
            key, VoltageOf(Now.AddHours(-4), 300), VoltageOf(Now.AddHours(-3), 310), VoltageOf(Now.AddHours(-2), 240));

        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());
        Assert.Empty(await ReadingsAsync(measurement));
        Assert.Equal(3, ItemsOf(await Planner.ReadAsync($"channels/{channel}/samples")).Count);
    }

    [Fact]
    public async Task AStateThatWasOverBeforeItsBatchCameMakesNoAlarm()
    {
        var measurement = await AddLimitedAsync();
        await AddVoltageChannelAsync(measurement, Main);
        var key = await ConnectAsync();
        Api.Clock.Advance(TimeSpan.FromHours(1));

        await StoreAsync(key, VoltageOf(Now.AddMinutes(-45), 300), VoltageOf(Now, 240));

        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());
        Assert.Single(await ReadingsAsync(measurement));
    }

    [Fact]
    public async Task AValueThatCameAfterANewerOneMakesNoAlarm()
    {
        var measurement = await AddLimitedAsync();
        await AddVoltageChannelAsync(measurement, Main);
        var key = await ConnectAsync();
        await SendVoltageAsync(key, 240);
        Api.Clock.Advance(TimeSpan.FromMinutes(20));
        await StoreAsync(key, VoltageOf(Now, 240));

        await StoreAsync(key, VoltageOf(Now.AddMinutes(-10), 300));

        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());
    }

    [Fact]
    public async Task AnOldValueMakesNoAlarmHoweverSeldomTheChannelSends()
    {
        var measurement = await AddLimitedAsync();
        await AddChannelAsync(ChannelOf(measurement, Main, "Voltage", Volt, expected: 86_400));
        var key = await ConnectAsync();
        Api.Clock.Advance(TimeSpan.FromHours(3));

        await StoreAsync(key, VoltageOf(Now.AddHours(-2), 300));
        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());

        await StoreAsync(key, VoltageOf(Now, 300));
        Assert.Single(await AlarmsAsync(measurement));
    }

    [Fact]
    public async Task ABadSampleWarnsNobodyAndAnUncertainOneDoes()
    {
        var measurement = await AddLimitedAsync();
        await AddVoltageChannelAsync(measurement, Main);
        var key = await ConnectAsync();

        await SendVoltageAsync(key, 300, "Bad");
        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Empty(await ReadingsAsync(measurement));

        await SendVoltageAsync(key, 300, "Uncertain");
        Assert.Single(await AlarmsAsync(measurement));
    }

    [Fact]
    public async Task AChannelForComparisonGivesTheMeterNothing()
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ChannelOf(meter, Main));
        await AddChannelAsync(ChannelOf(meter, "second"));
        var rule = await AddRuleAsync(meter, "Above", Rule(1000));
        var key = await ConnectAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(1));

        await StoreAsync(key, SampleOf(Main, Now, 500), SampleOf("second", Now, 2000));

        Assert.Equal(500, await PresentAsync(meter));
        Assert.Empty(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task ACounterThatStartsAgainWaitsForThePlanner()
    {
        var meter = await AddEnergyMeterAsync();
        var channel = await AddChannelAsync(ChannelOf(meter, Main));
        var key = await ConnectAsync();
        await SendEnergyAsync(key, 500);
        Assert.False((await ReadChannelAsync(channel)).GetProperty("needsReset").GetBoolean());

        await SendEnergyAsync(key, 3);

        Assert.Equal(500, await PresentAsync(meter));
        Assert.True((await ReadChannelAsync(channel)).GetProperty("needsReset").GetBoolean());

        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ResetAsync(meter, 3, at: Now);
        await SendEnergyAsync(key, 70);
        Assert.False((await ReadChannelAsync(channel)).GetProperty("needsReset").GetBoolean());
        Api.Clock.Advance(TimeSpan.FromHours(1));
        await SendEnergyAsync(key, 80);
        Assert.Equal(80, await PresentAsync(meter));
    }

    [Fact]
    public async Task AGaugeWithARuleIsJudgedByItsNewestValueOnly()
    {
        const int DaySeconds = 86_400;
        var gauge = await AddMeterAsync("Gauge", Volt);
        await AddChannelAsync(ChannelOf(gauge, Main, "Voltage", Volt, expected: DaySeconds));
        var rule = await AddRuleAsync(gauge, "Above", Rule(80));
        var key = await ConnectAsync();
        Api.Clock.Advance(TimeSpan.FromHours(5));

        await StoreAsync(key, VoltageOf(Now.AddHours(-4), 90), VoltageOf(Now, 60));

        Assert.Empty(await RuleWorkAsync(rule));
        Assert.Equal(0, await CountWorkAsync());
        Assert.Single(await HistoryAsync(gauge));

        // A day may pass between two values of this channel, so one from some hours ago still warns when it is the newest.
        Api.Clock.Advance(TimeSpan.FromHours(3));
        await StoreAsync(key, VoltageOf(Now.AddHours(-2), 95));
        Assert.Single(await RuleWorkAsync(rule));
    }

    [Fact]
    public async Task ManySamplesOfOneHourMakeOneReading()
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ChannelOf(meter, Main));
        var key = await ConnectAsync();
        Api.Clock.Advance(TimeSpan.FromHours(1));
        var start = Now.AddMinutes(-50);

        await StoreAsync(key, [.. Enumerable.Range(0, 50).Select(minute => SampleOf(Main, start.AddMinutes(minute), minute))]);

        Assert.Single(await HistoryAsync(meter));
    }

    private Task<Guid> AddVoltageChannelAsync(Guid measurement, string key) =>
        AddChannelAsync(ChannelOf(measurement, key, "Voltage", Volt));

    private static SampleBody VoltageOf(DateTimeOffset at, decimal value, string quality = "Good") =>
        SampleOf(Main, at, value, Volt, quality);

    /// <summary>One value a minute after everything before.</summary>
    private Task SendVoltageAsync(string key, decimal value, string quality = "Good")
    {
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        return StoreAsync(key, VoltageOf(Now, value, quality));
    }

    private Task SendEnergyAsync(string key, decimal value)
    {
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        return StoreAsync(key, SampleOf(Main, Now, value));
    }
}
