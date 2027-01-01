using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// A gap in the data is an event of the connection. It is no stop of the machine and does not touch its counter (D8-T). Runs
/// alone, because the sweep takes the channels of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class ConnectionEventTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Main = "main";

    [Fact]
    public async Task AGapIsOneEventAndNeitherAStopNorANewStartOfTheCounter()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();
        var last = Now;
        await StoreAsync(key, SampleOf(Main, last, 500));
        await SweepAsync();
        Assert.Empty(await EventsAsync(channel));

        await GoToAsync(last.AddHours(5));
        await SweepAsync();
        await SweepAsync();

        var open = Assert.Single(await EventsAsync(channel));
        Assert.Equal(last, open.GetProperty("lastSampleAt").GetDateTimeOffset());
        Assert.Equal(Now, open.GetProperty("openedAt").GetDateTimeOffset());
        Assert.True(IsEmpty(open, "endedAt"));

        await StoreAsync(key, SampleOf(Main, Now, 520));
        await SweepAsync();

        var ended = Assert.Single(await EventsAsync(channel));
        Assert.Equal(Now, ended.GetProperty("endedAt").GetDateTimeOffset());
        Assert.Equal(Now, ended.GetProperty("nextSampleAt").GetDateTimeOffset());
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM org.downtimes WHERE tenant_id = $1"));
        Assert.Equal(0, await CountAsync("SELECT count(*) FROM org.meter_readings WHERE tenant_id = $1 AND kind = 'Reset'"));
        var today = DateOnly.FromDateTime(last.UtcDateTime);
        Assert.Equal(20m, NumberOf(await SeriesAsync($"channels/{channel}", today, today.AddDays(1)), "useInGaps"));
    }

    [Fact]
    public async Task AChannelOutOfUseEndsItsEventWithoutAValue()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var never = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "never"));
        await StoreAsync(await ConnectAsync(), SampleOf(Main, Now, 500));
        await GoToAsync(Now.AddHours(5));
        await SweepAsync();

        Assert.Equal(HttpStatusCode.OK, (await RemoveSensorAsync(channel, Now)).Status);
        await SweepAsync();
        await SweepAsync();

        var ended = Assert.Single(await EventsAsync(channel));
        Assert.False(IsEmpty(ended, "endedAt"));
        Assert.True(IsEmpty(ended, "nextSampleAt"));

        // A connection that never brought a value has not been lost.
        Assert.Empty(await EventsAsync(never));
    }

    [Fact]
    public async Task TheTimeInWhichAChannelWasOffIsNoBreakOfItsConnection()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        await StoreAsync(await ConnectAsync(), SampleOf(Main, Now, 500));
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: false)).Status);

        await GoToAsync(Now.AddHours(5));
        await SweepAsync();
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: true)).Status);
        await SweepAsync();
        Assert.Empty(await EventsAsync(channel));

        // Now values are expected again, so their absence is a break.
        await GoToAsync(Now.AddHours(1));
        await SweepAsync();
        Assert.Single(await EventsAsync(channel));
    }

    [Fact]
    public async Task TwoWorkersOpenOneEventAndOnlyPeopleOfTheSiteSeeIt()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        await StoreAsync(await ConnectAsync(), SampleOf(Main, Now, 500));
        await GoToAsync(Now.AddHours(5));

        await Task.WhenAll(SweepAsync(), SweepAsync());

        Assert.Single(await EventsAsync(channel));
        Assert.Single(ItemsOf(await Technician.ReadAsync(PathOf(channel))));
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);
        Assert.Equal(NotFound, (await stranger.GetAsync(PathOf(channel))).Refusal);
    }

    private static string PathOf(Guid channel) => $"channels/{channel}/connection-events";

    private async Task<IReadOnlyList<JsonElement>> EventsAsync(Guid channel) =>
        ItemsOf(await Planner.ReadAsync(PathOf(channel)));

    private async Task SweepAsync()
    {
        await using var worker = CreateWorker();
        await worker.GetRequiredService<ConnectionSweep>().RunAsync(Token);
    }
}
