using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Samples are shown with their quality, and a channel can be checked without a change (A25).</summary>
public sealed class ChannelCheckTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Main = "main";

    [Fact]
    public async Task ABadSampleIsKeptAndShown()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main, unit: "MWh"));
        await StoreAsync(
            await ConnectAsync(), Mega(Now.AddMinutes(-30), 1), Mega(Now.AddMinutes(-15), 9, "Bad"),
            Mega(Now, 2, "Uncertain"));

        var samples = ItemsOf(await Planner.ReadAsync($"channels/{channel}/samples"));

        Assert.Equal(["Uncertain", "Bad", "Good"], samples.Select(row => TextOf(row, "quality")));
        Assert.Equal(
            (9m, 9000m),
            (samples[1].GetProperty("value").GetDecimal(), samples[1].GetProperty("meterValue").GetDecimal()));
        Assert.Single(ItemsOf(await Planner.ReadAsync($"channels/{channel}/samples?quality=Bad")));
        Assert.Equal(2, ItemsOf(await Planner.ReadAsync($"channels/{channel}/samples?pageSize=2")).Count);
    }

    [Fact]
    public async Task TheCheckTellsWhatWouldBecomeOfSamplesAndStoresNothing()
    {
        var meter = await AddEnergyMeterAsync();
        var channel = await AddChannelAsync(ChannelOf(meter, Main));
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "second"));
        var before = await CountAuditAsync();

        var answer = await Planner.PostAsync($"channels/{channel}/samples/check", new
        {
            samples = new[]
            {
                SampleOf(Main, Now, 5),
                SampleOf(Main, Now, 5, unit: "m³"),
                SampleOf("second", Now, 5),
                SampleOf(Main, Now.AddMinutes(1), 5),
            },
        });

        Assert.Equal(["Stored", "WrongUnit", "UnknownChannel", "Future"], OutcomesOf(answer));
        Assert.Equal(0, await CountSamplesAsync());
        Assert.Empty(await HistoryAsync(meter));
        Assert.Equal(before, await CountAuditAsync());
    }

    [Fact]
    public async Task TheConnectionTestTellsTheFirstThingThatIsMissing()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        Assert.Equal("NoConnection", await StateAsync(channel));

        await ConnectAsync(scope: "ReadWorkOrders");
        Assert.Equal("MissingScope", await StateAsync(channel));

        await RevokeAsync();
        await ConnectAsync(sites: await Admin.AddFacilityAsync("NORTH"));
        Assert.Equal("MissingSite", await StateAsync(channel));

        await RevokeAsync();
        var key = await ConnectAsync();
        Assert.Equal("NoSample", await StateAsync(channel));

        await StoreAsync(key, SampleOf(Main, Now, 1));
        Assert.Equal("Working", await StateAsync(channel));

        Api.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal("Silent", await StateAsync(channel));

        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: false)).Status);
        Assert.Equal("OutOfUse", await StateAsync(channel));
        Assert.Equal("ByHand", await StateAsync(await AddChannelAsync(ManualOf(await AddEnergyMeterAsync()))));
    }

    [Fact]
    public async Task TheConnectionTestTellsWhenAValueCameLastAlsoWhenItIsAnOldOne()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();
        var newest = Now;
        await StoreAsync(key, SampleOf(Main, newest, 10));
        Api.Clock.Advance(TimeSpan.FromHours(1));

        await StoreAsync(key, SampleOf(Main, newest.AddMinutes(-15), 9));

        var connection = await Planner.ReadAsync($"channels/{channel}/connection");
        var second = TimeSpan.FromSeconds(1);
        Assert.Equal(newest, connection.GetProperty("lastSampleAt").GetDateTimeOffset(), second);
        Assert.Equal(Now, connection.GetProperty("lastReceivedAt").GetDateTimeOffset(), second);
    }

    [Fact]
    public async Task OnlyAPlannerChecksAndPeopleOfOtherSitesFindNothing()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var body = new { samples = new[] { SampleOf(Main, Now, 5) } };

        Assert.Equal(
            HttpStatusCode.Forbidden, (await Technician.PostAsync($"channels/{channel}/samples/check", body)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Technician.GetAsync($"channels/{channel}/connection")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Technician.GetAsync($"channels/{channel}/samples")).Status);

        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"channels/{channel}/samples")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"channels/{channel}/connection")).Status);
        Assert.Equal(
            HttpStatusCode.NotFound, (await stranger.PostAsync($"channels/{channel}/samples/check", body)).Status);
    }

    private static SampleBody Mega(DateTimeOffset at, decimal value, string quality = "Good") =>
        SampleOf(Main, at, value, "MWh", quality);

    private async Task<string?> StateAsync(Guid channel) =>
        TextOf(await Planner.ReadAsync($"channels/{channel}/connection"), "state");

    private Task<long> CountAuditAsync() =>
        CountAsync("SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1");
}
