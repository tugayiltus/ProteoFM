using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>What a confirmed alarm opens, and what its end changes (WB7, ADR-0083).</summary>
public sealed class MachineAlarmTests(DatabaseFixture database) : MachineTestBase(database)
{
    private const string OtherCode = "E200";

    [Fact]
    public async Task TheRepetitionOfTheSameConfirmedAlarmOpensOneDowntimeAndOneFollowUpWork()
    {
        var key = await SetUpAsync();
        var start = Now.AddMinutes(-30);

        Assert.Equal(
            [null, null, null],
            await ReviewsAsync(key, Opened("m1", start), Opened("m2", start), Opened("m3", start.AddMinutes(10))));
        Assert.Equal(["Repeated"], OutcomesOf(await SendAsync(key, Opened("m1", start))));

        var downtime = await OnlyDowntimeAsync();
        Assert.Equal(start, downtime.GetProperty("values").GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(Meaning, TextOf(downtime.GetProperty("values"), "reason"));
        Assert.Null(EndOf(downtime));
        Assert.Equal(1, await CountWorkAsync());
        var work = await Planner.ReadAsync($"work-orders/{FollowUpOf(downtime)}");
        Assert.Contains(Meaning, work.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheEndSignalEndsTheDowntimeAndDoesNotApproveTheWork()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-30)));
        var work = FollowUpOf(await OnlyDowntimeAsync());
        await AssignAsync(work, Member);
        await ActAsync(Technician, work, "start");
        var before = await StateOfWorkAsync(work);

        Assert.Equal([null], await ReviewsAsync(key, Ended("m2", Now.AddMinutes(-5))));

        Assert.Equal(Now.AddMinutes(-5), EndOf(await OnlyDowntimeAsync()));
        Assert.StartsWith("InProgress ", before, StringComparison.Ordinal);
        Assert.Equal(before, await StateOfWorkAsync(work));
    }

    [Fact]
    public async Task AnEndWithoutAnyWorkDoneLeavesTheWorkOpen()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-30)));
        var work = FollowUpOf(await OnlyDowntimeAsync());
        var before = await StateOfWorkAsync(work);

        await ReviewsAsync(key, Ended("m2", Now.AddMinutes(-5)));

        Assert.StartsWith("Open ", before, StringComparison.Ordinal);
        Assert.Equal(before, await StateOfWorkAsync(work));
    }

    [Fact]
    public async Task TheSameAlarmInManyMessagesAtTheSameMomentOpensOneDowntimeAndOneWork()
    {
        var key = await SetUpAsync();
        var start = Now.AddMinutes(-30);

        var answers = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(row => SendAsync(key, Opened("same", start), Opened($"own-{row}", start))));

        Assert.Equal(6, answers.SelectMany(OutcomesOf).Count(outcome => outcome == "Stored"));
        Assert.Equal(4, answers.SelectMany(OutcomesOf).Count(outcome => outcome == "Repeated"));
        Assert.Equal((1, 1, 6), (await CountDowntimesAsync(), await CountWorkAsync(), await CountEventsAsync()));
    }

    [Fact]
    public async Task TwoAlarmsOfOneMachineAtTheSameMomentShareOneDowntimeAndTheLastEndCounts()
    {
        var key = await SetUpAsync();
        await AddCodeAsync(OtherCode, StopTerms("The gate is open"));
        var start = Now.AddMinutes(-30);

        await Task.WhenAll(
            SendAsync(key, Opened("a", start)), SendAsync(key, Opened("b", start, OtherCode)));

        Assert.Equal((1, 1), (await CountDowntimesAsync(), await CountWorkAsync()));
        await ReviewsAsync(key, Ended("a-end", Now.AddMinutes(-20)));
        Assert.Null(EndOf(await OnlyDowntimeAsync()));
        await ReviewsAsync(key, Ended("b-end", Now.AddMinutes(-10), OtherCode));
        Assert.Equal(Now.AddMinutes(-10), EndOf(await OnlyDowntimeAsync()));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task OnlyAMarkedCodeOpensADowntimeWhateverTheMachineCallsIt()
    {
        await AddCodeAsync("W1", PlainTerms("The filter is dirty"));
        await AddDeviceAsync();
        var key = await ConnectMachinesAsync();

        Assert.Equal(
            [null, null, null],
            await ReviewsAsync(
                key, Opened("m1", Now.AddMinutes(-3), "W1"), Opened("m2", Now.AddMinutes(-2), "never-seen"),
                Opened("m3", Now.AddMinutes(-1), "fault", kind: "Fault")));

        Assert.Equal((0, 0), (await CountDowntimesAsync(), await CountWorkAsync()));
        var unknown = ItemsOf(await Planner.ReadAsync("machine-codes?isNamed=false"));
        Assert.Equal(["fault", "never-seen"], unknown.Select(row => TextOf(row, "code")));
        Assert.All(unknown, row => Assert.True(IsEmpty(row, "meaning")));
    }

    [Fact]
    public async Task AFaultWithAMarkedCodeIsAConfirmedDowntime()
    {
        var key = await SetUpAsync();

        await ReviewsAsync(key, Opened("m1", Now, kind: "Fault"));

        Assert.Equal((1, 1), (await CountDowntimesAsync(), await CountWorkAsync()));
    }

    [Fact]
    public async Task AGapInTheValuesAndAMachineThatSaysNothingAreNoDowntime()
    {
        var key = await SetUpAsync();
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "main"));
        await StoreAsync(await ConnectAsync(), SampleOf("main", Now, 1));
        await ReviewsAsync(key, Opened("m1", Now, "W1", kind: "Warning"));
        var work = await CountWorkAsync();

        Api.Clock.Advance(TimeSpan.FromHours(6));
        await AskForReadingsAsync();

        Assert.Equal((0, work), (await CountDowntimesAsync(), await CountWorkAsync()));
    }

    [Fact]
    public async Task ANewStartOfTheSameAlarmUsesTheWorkThatNobodyFinished()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(
            key, Opened("m1", Now.AddMinutes(-60)), Ended("m2", Now.AddMinutes(-50)), Opened("m3", Now.AddMinutes(-40)));

        var downtimes = await DowntimeListAsync();

        Assert.Equal(2, downtimes.Count);
        Assert.Single(downtimes.Select(FollowUpOf).Distinct());
        Assert.Equal(1, await CountWorkAsync());

        await ActAsync(Planner, FollowUpOf(downtimes[0]), "cancel", version => new { version, reason = "Not needed." });
        await ReviewsAsync(key, Ended("m4", Now.AddMinutes(-30)), Opened("m5", Now.AddMinutes(-20)));
        Assert.Equal((3, 2), (await CountDowntimesAsync(), await CountWorkAsync()));
    }

    [Fact]
    public async Task ANewStopGetsNewWorkWhenTheWorkBeforeWaitsForItsReview()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-60)));
        var first = FollowUpOf(await OnlyDowntimeAsync());
        await AssignAndDeliverAsync(first);
        Assert.StartsWith("PendingReview ", await StateOfWorkAsync(first), StringComparison.Ordinal);

        await ReviewsAsync(key, Ended("m2", Now.AddMinutes(-50)), Opened("m3", Now.AddMinutes(-40)));

        Assert.Equal((2, 2), (await CountDowntimesAsync(), await CountWorkAsync()));
        Assert.Equal(2, (await DowntimeListAsync()).Select(FollowUpOf).Distinct().Count());
    }

    [Theory]
    [InlineData("PendingReview")]
    [InlineData("Closed")]
    [InlineData("Cancelled")]
    public async Task AnotherAlarmInAnOpenDowntimeGetsNewWorkWhenTheFirstOneIsFinished(string state)
    {
        var key = await SetUpAsync();
        await AddCodeAsync(OtherCode, StopTerms("The gate is open"));
        await AddCodeAsync("E300", StopTerms("The belt is torn"));
        await ReviewsAsync(key, Opened("a", Now.AddMinutes(-60)));
        var first = FollowUpOf(await OnlyDowntimeAsync());
        if (state is "Cancelled")
        {
            await ActAsync(Planner, first, "cancel", version => new { version, reason = "Not needed." });
        }
        else
        {
            await AssignAndDeliverAsync(first);
        }

        if (state is "Closed")
        {
            await ActAsync(Planner, first, "close");
        }

        Assert.StartsWith($"{state} ", await StateOfWorkAsync(first), StringComparison.Ordinal);

        // The third alarm finds the work that the second one got.
        await ReviewsAsync(
            key, Opened("b", Now.AddMinutes(-40), OtherCode), Opened("c", Now.AddMinutes(-30), "E300"));

        Assert.Equal(first, FollowUpOf(await OnlyDowntimeAsync()));
        Assert.Equal(2, await CountWorkAsync());
        var alarms = (await Planner.ReadAsync($"assets/{Pump}/signals")).GetProperty("openAlarms").EnumerateArray()
            .ToDictionary(row => TextOf(row, "code")!, WorkOf);
        Assert.Equal(first, alarms[StopCode]);
        Assert.NotEqual(first, alarms[OtherCode]);
        Assert.Equal(alarms[OtherCode], alarms["E300"]);
    }

    [Fact]
    public async Task ACodeThatIsMarkedWhileItsAlarmIsOpenOpensADowntimeAtTheNextStart()
    {
        var code = await AddCodeAsync(terms: PlainTerms(Meaning));
        await AddDeviceAsync();
        var key = await ConnectMachinesAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-30)));

        var marked = await Planner.PutAsync($"machine-codes/{code}", new { version = 1, terms = StopTerms() });
        Assert.True(marked.Status == HttpStatusCode.OK, $"{marked.Status} {marked.Body}");

        Assert.Equal(
            [null, null], await ReviewsAsync(key, Opened("m2", Now.AddMinutes(-20)), Ended("m3", Now.AddMinutes(-15))));
        Assert.Equal((0, 0), (await CountDowntimesAsync(), await CountWorkAsync()));
        Assert.Equal([null], await ReviewsAsync(key, Opened("m4", Now.AddMinutes(-10))));
        Assert.Equal((1, 1), (await CountDowntimesAsync(), await CountWorkAsync()));
    }

    [Fact]
    public async Task ADowntimeOfAMachineNamesTheMachineAndNoPerson()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now));

        var downtime = await OnlyDowntimeAsync();

        Assert.True(IsEmpty(downtime, "recordedByName"));
        var machine = downtime.GetProperty("machine");
        Assert.Equal(
            (Controller, Machine, StopCode),
            (TextOf(machine, "sourceSystem"), TextOf(machine, "device"), TextOf(machine, "code")));
        Assert.Equal(2, await CountAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND actor_user_id IS NULL "
            + "AND action IN ('downtime.recorded', 'work_order.alarmed')"));
    }

    [Fact]
    public async Task AnAssetOutOfUseOpensNothingAndGoesToReview()
    {
        var key = await SetUpAsync();
        await UseAssetAsync(Pump, isActive: false);

        Assert.Equal(
            ["AssetOutOfUse", "EndWithoutStart", "AssetOutOfUse"],
            await ReviewsAsync(
                key, Opened("m1", Now.AddMinutes(-30)), Ended("m2", Now.AddMinutes(-25)), Opened("m3", Now.AddMinutes(-20))));
        Assert.Equal((0, 0, 0), (await CountDowntimesAsync(), await CountWorkAsync(), await CountAlarmsAsync()));

        // The machine says it again when the asset is in use.
        await UseAssetAsync(Pump, isActive: true);
        Assert.Equal([null], await ReviewsAsync(key, Opened("m4", Now.AddMinutes(-10))));
        Assert.Equal((1, 1, 1), (await CountDowntimesAsync(), await CountWorkAsync(), await CountAlarmsAsync()));
    }

    [Fact]
    public async Task ADowntimeOfAPersonStaysAsItIsAndGetsOneWork()
    {
        var key = await SetUpAsync();
        var start = Now.AddHours(-2);
        var recorded = await Technician.PostAsync(
            DowntimesOf(Pump), new { isPlanned = false, startedAt = start, reason = "The bearing is hot." });
        Assert.Equal(HttpStatusCode.Created, recorded.Status);

        Assert.Equal(
            [null, null], await ReviewsAsync(key, Opened("m1", Now.AddHours(-1)), Opened("m2", Now.AddMinutes(-50))));
        Assert.Equal(["HeldByPerson"], await ReviewsAsync(key, Ended("m3", Now.AddMinutes(-30))));

        var downtime = await OnlyDowntimeAsync();
        Assert.Equal(recorded.Id, downtime.GetProperty("id").GetGuid());
        Assert.Equal("The bearing is hot.", TextOf(downtime.GetProperty("values"), "reason"));
        Assert.Equal(start, downtime.GetProperty("values").GetProperty("startedAt").GetDateTimeOffset());
        Assert.Null(EndOf(downtime));
        Assert.False(IsEmpty(downtime, "recordedByName"));
        Assert.True(IsEmpty(downtime, "machine"));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task ADowntimeThatAPersonCorrectedIsNotEndedByTheMachine()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddHours(-1)));
        var before = await OnlyDowntimeAsync();
        var corrected = await Planner.PutAsync($"{DowntimesOf(Pump)}/{before.GetProperty("id").GetGuid()}", new
        {
            version = before.GetProperty("version").GetInt32(),
            isPlanned = false,
            startedAt = Now.AddHours(-2),
            reason = "It stood still before the alarm.",
            correctionReason = "The machine was late.",
        });
        Assert.True(corrected.Status == HttpStatusCode.OK, $"{corrected.Status} {corrected.Body}");

        Assert.Equal(["HeldByPerson"], await ReviewsAsync(key, Ended("m2", Now)));

        var downtime = await OnlyDowntimeAsync();
        Assert.Null(EndOf(downtime));
        Assert.Equal("It stood still before the alarm.", TextOf(downtime.GetProperty("values"), "reason"));
    }

    [Fact]
    public async Task ADowntimeThatAPersonEndedKeepsItsEnd()
    {
        var key = await SetUpAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddHours(-1)));
        var before = await OnlyDowntimeAsync();
        var ended = await Technician.PostAsync(
            $"{DowntimesOf(Pump)}/{before.GetProperty("id").GetGuid()}/end",
            new { version = before.GetProperty("version").GetInt32(), endedAt = Now.AddMinutes(-40) });
        Assert.Equal(HttpStatusCode.OK, ended.Status);

        await ReviewsAsync(key, Ended("m2", Now.AddMinutes(-10)));

        Assert.Equal(Now.AddMinutes(-40), EndOf(await OnlyDowntimeAsync()));
    }
}
