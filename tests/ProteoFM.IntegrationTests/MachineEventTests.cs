using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>How the messages of a machine come in, and what happens to those in the wrong order (WB7, ADR-0083).</summary>
public sealed class MachineEventTests(DatabaseFixture database) : MachineTestBase(database)
{
    private static readonly string[] Scopes = [Sending];

    [Fact]
    public async Task OnlyAKeyWithThisScopeSendsEvents()
    {
        await SetUpAsync();
        var samples = await ConnectAsync("gateway");
        var message = Opened("m1", Now);

        Assert.Equal((HttpStatusCode.Unauthorized, "integration.key_invalid"), (await SendAsync(key: null, message)).Refusal);
        Assert.Equal((HttpStatusCode.Unauthorized, "integration.key_invalid"), (await SendAsync("not-a-key", message)).Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "integration.scope_missing"), (await SendAsync(samples, message)).Refusal);
        Assert.Equal((0, 0), (await CountEventsAsync(), await CountDowntimesAsync()));
    }

    [Fact]
    public async Task AKeyForEventsSendsNoSamples()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "main"));

        Assert.Equal(
            (HttpStatusCode.Forbidden, "integration.scope_missing"),
            (await PushAsync(await ConnectMachinesAsync(), [SampleOf("main", Now, 1)])).Refusal);
    }

    [Fact]
    public async Task AConnectionReachesOnlyMachinesOfItsSystemAndItsSites()
    {
        var far = await Admin.AddFacilityAsync("B2");
        await AddCodeAsync();
        await AddDeviceAsync();
        await AddDeviceAsync(await AddAssetAsync("P-B2", far), "far");
        var near = await ConnectMachinesAsync();
        var other = await ConnectAsync("other-plc", Sending);
        EventBody[] batch = [Opened("m1", Now, device: "far"), Opened("m2", Now)];

        Assert.Equal(["UnknownDevice", "UnknownDevice"], OutcomesOf(await SendAsync(other, batch)));
        Assert.Equal(["UnknownDevice", "Stored"], OutcomesOf(await SendAsync(near, batch)));

        // A system has one open connection at a time.
        await RevokeAsync(Controller);
        var both = await ConnectMachinesAsync(Organization.FacilityId, far);
        Assert.Equal(["Stored", "Repeated"], OutcomesOf(await SendAsync(both, batch)));
        Assert.Equal((2, 2), (await CountDowntimesAsync(), await CountWorkAsync()));
    }

    [Fact]
    public async Task TheSameMachineAndMessageInTwoOrganizationsNeverMix()
    {
        var ours = await SetUpAsync();
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);
        var issued = await stranger.PostAsync("integrations/connectors", new
        {
            name = "Theirs",
            sourceSystem = Controller,
            scopes = Scopes,
            facilityIds = new[] { other.FacilityId },
            validDays = 365,
        });
        Assert.Equal(HttpStatusCode.Created, issued.Status);

        Assert.Equal(["UnknownDevice"], OutcomesOf(await SendAsync(TextOf(issued.Body, "key"), Opened("m1", Now))));
        Assert.Equal(0, await CountEventsAsync());
        Assert.Equal(["Stored"], OutcomesOf(await SendAsync(ours, Opened("m1", Now))));

        var stop = Assert.Single(await EventsAsync());
        foreach (var path in new[] { "machine-events", "machine-codes", "machine-devices" })
        {
            Assert.Empty(ItemsOf(await stranger.ReadAsync(path)));
        }

        Assert.Equal(NotFound, (await stranger.GetAsync($"assets/{Pump}/signals")).Refusal);
        Assert.Equal(NotFound, (await stranger.PostAsync(
            $"machine-events/{stop.GetProperty("id").GetGuid()}/review", new { version = 1, note = "x" })).Refusal);
    }

    [Fact]
    public async Task ARepeatedMessageChangesNothingAndAnotherOneWithItsIdIsAConflict()
    {
        var key = await SetUpAsync();
        var first = Opened("m1", Now.AddMinutes(-10));
        await ReviewsAsync(key, first, Ended("m2", Now.AddMinutes(-5)));

        Assert.Equal(
            ["Repeated", "Conflict", "Conflict", "Conflict"],
            OutcomesOf(await SendAsync(
                key, first, first with { OccurredAt = Now }, first with { Code = "other" }, first with { State = "Ended" })));

        Assert.Equal((2, 1), (await CountEventsAsync(), await CountDowntimesAsync()));
        Assert.Equal(Now.AddMinutes(-5), EndOf(await OnlyDowntimeAsync()));
    }

    [Fact]
    public async Task EveryWrongMessageGetsItsReasonAndTheGoodOnesAreKept()
    {
        var key = await SetUpAsync();

        Assert.Equal(
            ["WrongField", "WrongField", "UnknownDevice", "Future", "TooOld", "Stored"],
            OutcomesOf(await SendAsync(
                key, Opened(" ", Now), Opened("m1", Now, new string('x', 51)), Opened("m2", Now, device: "other"),
                Opened("m3", Now.AddSeconds(1)), Opened("m4", Now.AddDays(-31)), Opened("m5", Now))));

        Assert.Equal(1, await CountEventsAsync());
    }

    [Fact]
    public async Task SpacesAroundACodeAndAKeyDoNotCount()
    {
        var key = await SetUpAsync();
        var start = Now.AddMinutes(-10);

        Assert.Equal(
            ["Stored", "Repeated", "WrongField", "WrongField"],
            OutcomesOf(await SendAsync(
                key, Opened("m1", start, $" {StopCode} ", $"{Machine} "), Opened("m1", start), Opened("m2", start, "  "),
                Opened("m3", start, device: "  "))));

        Assert.Equal((1, 1), (await CountDowntimesAsync(), await CountEventsAsync()));
        Assert.Equal([StopCode], ItemsOf(await Planner.ReadAsync("machine-codes")).Select(row => TextOf(row, "code")));
    }

    [Fact]
    public async Task AMessageIsRepeatedAlsoAfterItsKeyWentToAnotherMachine()
    {
        await AddCodeAsync();
        var first = await AddDeviceAsync();
        await AddDeviceAsync(key: "press-2");
        var key = await ConnectMachinesAsync();
        var message = Opened("m1", Now.AddMinutes(-10));
        await ReviewsAsync(key, message);
        var stopped = await Planner.PutAsync($"machine-devices/{first}", new { version = 1, isActive = false });
        Assert.Equal(HttpStatusCode.OK, stopped.Status);
        await AddDeviceAsync(await AddAssetAsync("P-2"));

        Assert.Equal(
            ["Repeated", "Conflict"], OutcomesOf(await SendAsync(key, message, message with { Device = "press-2" })));
        Assert.Equal((1, 1), (await CountEventsAsync(), await CountDowntimesAsync()));
    }

    [Fact]
    public async Task ABatchIsBounded()
    {
        var key = await SetUpAsync();

        Assert.Equal(["events"], (await SendAsync(key)).Fields);
        Assert.Equal(
            ["events"], (await SendAsync(key, [.. Enumerable.Range(0, 101).Select(row => Opened($"m{row}", Now))])).Fields);
        Assert.Equal(0, await CountEventsAsync());
    }

    [Fact]
    public async Task AnEndWithoutAStartGoesToReviewAndOpensNothing()
    {
        var key = await SetUpAsync();

        Assert.Equal(["EndWithoutStart"], await ReviewsAsync(key, Ended("m1", Now.AddMinutes(-5))));

        Assert.Equal((0, 0), (await CountDowntimesAsync(), await CountWorkAsync()));

        // The start came late. It is over already, so it opens nothing either.
        Assert.Equal(["OutOfOrder"], await ReviewsAsync(key, Opened("m2", Now.AddMinutes(-10))));
        Assert.Equal((0, 0), (await CountDowntimesAsync(), await CountWorkAsync()));
        Assert.Equal(2, (await EventsAsync("&needsReview=true")).Count);
    }

    [Fact]
    public async Task AnEndThatIsNotAfterItsStartGoesToReviewAndTheDowntimeGoesOn()
    {
        var key = await SetUpAsync();
        var start = Now.AddMinutes(-30);

        Assert.Equal(
            [null, "EndBeforeStart", "EndBeforeStart"],
            await ReviewsAsync(key, Opened("m1", start), Ended("m2", start.AddMinutes(-1)), Ended("m3", start)));

        Assert.Null(EndOf(await OnlyDowntimeAsync()));
    }

    [Fact]
    public async Task AnOldEventAfterANewOneChangesNothing()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-30)), Opened("m2", Now.AddMinutes(-10)));

        // The machine said ten minutes ago that it stands still, so an older end is not the end.
        Assert.Equal(
            ["OutOfOrder", "OutOfOrder"],
            await ReviewsAsync(key, Ended("m3", Now.AddMinutes(-20)), Opened("m4", Now.AddMinutes(-40))));
        var open = await OnlyDowntimeAsync();
        Assert.Null(EndOf(open));
        Assert.Equal(Now.AddMinutes(-30), open.GetProperty("values").GetProperty("startedAt").GetDateTimeOffset());

        Assert.Equal([null], await ReviewsAsync(key, Ended("m5", Now.AddMinutes(-5))));
        Assert.Equal(["OutOfOrder"], await ReviewsAsync(key, Opened("m6", Now.AddMinutes(-15))));
        Assert.Equal(Now.AddMinutes(-5), EndOf(await OnlyDowntimeAsync()));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task AnAlarmInsideADowntimeThatIsOverGoesToReview()
    {
        var key = await SetUpAsync();
        var recorded = await Technician.PostAsync(DowntimesOf(Pump), new
        {
            isPlanned = false,
            startedAt = Now.AddHours(-3),
            endedAt = Now.AddHours(-1),
            reason = "The bearing is hot.",
        });
        Assert.Equal(HttpStatusCode.Created, recorded.Status);

        Assert.Equal(["Overlap"], await ReviewsAsync(key, Opened("m1", Now.AddHours(-2))));

        Assert.Equal(recorded.Id, (await OnlyDowntimeAsync()).GetProperty("id").GetGuid());
        Assert.Equal((0, 0), (await CountWorkAsync(), await CountAlarmsAsync()));

        // The machine says it again after that downtime, so it stands still again.
        Assert.Equal([null], await ReviewsAsync(key, Opened("m2", Now.AddMinutes(-30))));
        Assert.Equal((2, 1, 1), (await CountDowntimesAsync(), await CountWorkAsync(), await CountAlarmsAsync()));
    }

    [Fact]
    public async Task APlannerLooksAtAMessageOnce()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Ended("m1", Now.AddMinutes(-5)), Opened("m2", Now));
        var waiting = Assert.Single(await EventsAsync("&needsReview=true"));
        var path = $"machine-events/{waiting.GetProperty("id").GetGuid()}/review";
        var body = new { version = waiting.GetProperty("version").GetInt32(), note = "The controller was restarted." };

        Assert.Equal(NotAllowed, (await Technician.PostAsync(path, body)).Refusal);
        var reviewed = await Planner.PostAsync(path, body);

        Assert.Equal(HttpStatusCode.OK, reviewed.Status);
        Assert.Equal("The controller was restarted.", TextOf(reviewed.Body, "reviewNote"));
        Assert.False(IsEmpty(reviewed.Body, "reviewedByName"));
        Assert.Empty(await EventsAsync("&needsReview=true"));
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await Planner.PostAsync(path, body)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "machine_event.nothing_to_review"),
            (await Planner.PostAsync(path, body with { version = body.version + 1 })).Refusal);
    }

    [Fact]
    public async Task APersonEndsAnAlarmWhoseEndNeverCameAndTheDowntimeGoesOn()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-30)));
        var alarm = await OpenAlarmAsync();
        var path = $"machine-alarms/{alarm.GetProperty("id").GetGuid()}/end";
        var body = new { version = alarm.GetProperty("version").GetInt32(), reason = "The controller was replaced." };

        Assert.Equal(NotAllowed, (await Technician.PostAsync(path, body)).Refusal);
        var ended = await Planner.PostAsync(path, body);

        Assert.Equal(HttpStatusCode.OK, ended.Status);
        Assert.Equal(Now, ended.Body.GetProperty("endedAt").GetDateTimeOffset());
        Assert.Null(EndOf(await OnlyDowntimeAsync()));
        Assert.Equal(
            (HttpStatusCode.Conflict, "machine_alarm.ended"),
            (await Planner.PostAsync(path, body with { version = body.version + 1 })).Refusal);
    }

    [Fact]
    public async Task AStartFromBeforeTheEndThatAPersonGaveOpensNothing()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-30)));
        var alarm = await OpenAlarmAsync();
        var ended = await Planner.PostAsync(
            $"machine-alarms/{alarm.GetProperty("id").GetGuid()}/end",
            new { version = alarm.GetProperty("version").GetInt32(), reason = "The controller was replaced." });
        Assert.Equal(HttpStatusCode.OK, ended.Status);

        // The gateway kept these messages and sends them late.
        Assert.Equal(
            ["OutOfOrder", "OutOfOrder"], await ReviewsAsync(key, Opened("m2", Now.AddMinutes(-10)), Opened("m3", Now)));
        Assert.Equal((1, 1, 1), (await CountAlarmsAsync(), await CountDowntimesAsync(), await CountWorkAsync()));

        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal([null], await ReviewsAsync(key, Opened("m4", Now)));
        Assert.Equal(2, await CountAlarmsAsync());
    }
}
