using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Which channel brings the values of a meter, and who may say so (I2, A25).</summary>
public sealed class ChannelTests(DatabaseFixture database) : ChannelTestBase(database)
{
    [Fact]
    public async Task AChannelNamesItsMeterItsUnitAndItsSource()
    {
        var meter = await AddEnergyMeterAsync();

        var details = await CreatedAsync(ChannelOf(meter, "main", unit: "Wh", source: "Machine"));

        var channel = ChannelIn(details);
        Assert.Equal(
            ("Machine", "Wh", "Energy", Building, "main"),
            (TextOf(channel, "source"), TextOf(channel, "unit"), TextOf(channel, "quantity"),
                TextOf(channel, "sourceSystem"), TextOf(channel, "key")));
        var place = channel.GetProperty("meter");
        Assert.Equal((meter, KilowattHour), (place.GetProperty("id").GetGuid(), TextOf(place, "unit")));
        Assert.Equal(Pump, place.GetProperty("asset").GetProperty("id").GetGuid());
        Assert.True(channel.GetProperty("counts").GetBoolean());
        Assert.True(channel.GetProperty("isSilent").GetBoolean());
        var choice = Assert.Single(details.GetProperty("choices").EnumerateArray());
        Assert.True(IsEmpty(choice, "reason"));
        var listed = Assert.Single(ItemsOf(await Planner.ReadAsync($"channels?meterId={meter}")));
        Assert.Equal(channel.GetProperty("id").GetGuid(), listed.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task AMeasurementGetsAChannelToo()
    {
        var measurement = await AddMeasurementAsync();

        var details = await CreatedAsync(ChannelOf(measurement, "u1", "Voltage", "mV"));

        Assert.True(ChannelIn(details).GetProperty("meter").GetProperty("isMeasurement").GetBoolean());
    }

    [Theory]
    [InlineData("Energy", "kW")]
    [InlineData("Power", "kW")]
    [InlineData("Energy", "rounds")]
    public async Task AUnitOfAnotherQuantityIsRefused(string quantity, string unit)
    {
        var meter = await AddEnergyMeterAsync();

        Assert.Equal(WrongUnit, (await Planner.PostAsync("channels", ChannelOf(meter, "main", quantity, unit))).Refusal);
    }

    [Fact]
    public async Task ACounterTakesNoTemperature()
    {
        var counter = await AddMeterAsync(unit: Celsius);
        var gauge = await AddMeterAsync("Gauge", Celsius);

        Assert.Equal(WrongUnit, (await Planner.PostAsync("channels", ChannelOf(counter, "t1", "Temperature", "K"))).Refusal);
        await AddChannelAsync(ChannelOf(gauge, "t2", "Temperature", "K"));
    }

    [Fact]
    public async Task AMachineNeedsAKeyAndAnIntervalAndAPersonHasNeither()
    {
        var meter = await AddEnergyMeterAsync();

        var silent = await Planner.PostAsync("channels", ChannelOf(meter, "main", expected: null));
        var hasty = await Planner.PostAsync("channels", ChannelOf(meter, "main", expected: 9));
        var named = await Planner.PostAsync("channels", ChannelOf(meter, "main", source: "Manual"));

        Assert.Equal("required", CodeOf(silent, "expectedSeconds"));
        Assert.Equal("not_supported", CodeOf(hasty, "expectedSeconds"));
        Assert.Equal("not_supported", CodeOf(named, "key"));
        await AddChannelAsync(ManualOf(meter));
    }

    [Fact]
    public async Task AKeyNamesOneChannelAndAMeterIsReadByHandInOne()
    {
        var first = await AddEnergyMeterAsync();
        var second = await AddEnergyMeterAsync();
        await AddChannelAsync(ChannelOf(first, "main"));
        await AddChannelAsync(ManualOf(first));

        var taken = (HttpStatusCode.Conflict, "channel.exists");
        Assert.Equal(taken, (await Planner.PostAsync("channels", ChannelOf(second, "main"))).Refusal);
        Assert.Equal(taken, (await Planner.PostAsync("channels", ManualOf(first))).Refusal);
        await AddChannelAsync(ChannelOf(second, "main", system: "other"));
    }

    [Fact]
    public async Task OneChannelCountsAndAChangeOfItStaysOnRecord()
    {
        var meter = await AddEnergyMeterAsync();
        var machine = await AddChannelAsync(ChannelOf(meter, "plc", source: "Machine"));
        var gateway = await AddChannelAsync(ChannelOf(meter, "gate"));
        Assert.Equal((true, false), (await CountsAsync(machine), await CountsAsync(gateway)));

        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        var changed = await CountChannelAsync(gateway);

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal((false, true), (await CountsAsync(machine), await CountsAsync(gateway)));
        var choices = changed.Body.GetProperty("choices").EnumerateArray().ToList();
        Assert.Equal([gateway, machine], choices.ConvertAll(row => row.GetProperty("channelId").GetGuid()));
        Assert.Equal("The gateway is more exact.", TextOf(choices[0], "reason"));
        Assert.False(IsEmpty(choices[0], "chosenBy"));
        Assert.Equal(1, await CountAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'channel.chosen'"));
    }

    [Fact]
    public async Task OnlyAnotherChannelInUseCanBeChosenAndItNeedsAReason()
    {
        var meter = await AddEnergyMeterAsync();
        var machine = await AddChannelAsync(ChannelOf(meter, "plc", source: "Machine"));
        var gateway = await AddChannelAsync(ChannelOf(meter, "gate"));
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(gateway, isActive: false)).Status);

        Assert.Equal((HttpStatusCode.Conflict, "channel.counts_already"), (await CountChannelAsync(machine)).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "channel.out_of_use"), (await CountChannelAsync(gateway)).Refusal);
        Assert.Equal("required", CodeOf(await CountChannelAsync(gateway, " "), "reason"));
    }

    [Fact]
    public async Task TwoChoicesAtTheSameTimeLeaveOneChannelThatCounts()
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ChannelOf(meter, "a"));
        var second = await AddChannelAsync(ChannelOf(meter, "b"));
        var third = await AddChannelAsync(ChannelOf(meter, "c"));

        var answers = await Task.WhenAll(CountChannelAsync(second), CountChannelAsync(third));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        var rows = ItemsOf(await Planner.ReadAsync($"channels?meterId={meter}"));
        Assert.Single(rows, row => row.GetProperty("counts").GetBoolean());
    }

    [Fact]
    public async Task AnOldVersionChangesNothing()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "main"));
        var body = new { version = 1, name = "Hall", expectedSeconds = 60, isSubmeter = true, isActive = true };

        var changed = await Planner.PutAsync($"channels/{channel}", body);

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await Planner.PutAsync($"channels/{channel}", body)).Refusal);
        var row = ChannelIn(await ReadChannelAsync(channel));
        Assert.Equal(("Hall", 60, true),
            (TextOf(row, "name"), row.GetProperty("expectedSeconds").GetInt32(), row.GetProperty("isSubmeter").GetBoolean()));
    }

    [Fact]
    public async Task WhoeverPlansWorkSetsUpChannelsAndWhoeverSeesTheAssetReadsThem()
    {
        var meter = await AddEnergyMeterAsync();
        var channel = await AddChannelAsync(ChannelOf(meter, "main"));
        var forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal(forbidden, (await Technician.PostAsync("channels", ChannelOf(meter, "other"))).Refusal);
        Assert.Equal(forbidden, (await Technician.PostAsync($"channels/{channel}/count", new { version = 1, reason = "x" })).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Technician.GetAsync($"channels/{channel}")).Status);
        var guard = await SignInAsync("requester", Role.Requester);
        Assert.Equal(forbidden, (await guard.Client.GetAsync("channels")).Refusal);
    }

    [Fact]
    public async Task AChannelOfAnotherSiteAndOfAnotherOrganizationStaysHidden()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddFarMeterAsync(await Admin.AddFacilityAsync("NORTH")), "far"));
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        Assert.Equal(NotFound, (await Technician.GetAsync($"channels/{channel}")).Refusal);
        Assert.Empty(ItemsOf(await Technician.ReadAsync("channels")));
        Assert.Equal(NotFound, (await stranger.GetAsync($"channels/{channel}")).Refusal);
        Assert.Empty(ItemsOf(await stranger.ReadAsync("channels")));
    }

    [Fact]
    public async Task TheUnitsAreToldForEachQuantity()
    {
        var units = await Planner.ReadAsync("channels/units");

        var energy = units.EnumerateArray().Single(row => TextOf(row, "quantity") == "Energy");
        Assert.Contains(KilowattHour, energy.GetProperty("units").EnumerateArray().Select(unit => unit.GetString()));
        Assert.Equal(JsonValueKind.Array, units.ValueKind);
    }
}
