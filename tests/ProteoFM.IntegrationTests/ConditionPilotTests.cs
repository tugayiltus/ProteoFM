using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Reliability;
using Xunit;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// A person tries the comparison with the machine's own past on one channel (D8, A24). The history has 90 days: 60 to learn
/// from and 30 to try it. The pump shows 200 V, and 260 V in the hours before it fails.
/// </summary>
public sealed class ConditionPilotTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const int Days = 90;
    private const int DaysToLearn = 60;
    private const int HoursOfADay = 24;
    private const string Fill =
        """
        INSERT INTO org.samples (tenant_id, channel_id, observed_at, value, quality, received_at)
        SELECT $1, $2, hour, CASE WHEN EXISTS (
            SELECT 1 FROM org.downtimes AS stop
            WHERE stop.asset_id = $5 AND hour < stop.started_at
                AND hour >= stop.started_at - make_interval(hours => $6)) THEN 260 ELSE 200 END, 'Good', hour
        FROM generate_series($3::timestamptz, $4::timestamptz - interval '1 hour', interval '1 hour') hour
        """;

    private static readonly int[] Failures = [50, 52, 54, 70, 80];

    private DateTimeOffset Start => new(Now.UtcDateTime.Date.AddDays(-Days), TimeSpan.Zero);

    [Fact]
    public async Task ARunNamesFalseAlarmsMissedFailuresLeadTimeAndCoverageOfBothRules()
    {
        var channel = await AddHistoryAsync();

        var run = await StartedAsync(channel);

        var result = ResultOf(run);
        Assert.Equal(PilotMethod.Name, TextOf(run, "method"));
        Assert.Equal(PilotMethod.Version, run.GetProperty("methodVersion").GetInt32());
        Assert.Equal(Start.AddDays(DaysToLearn), result.GetProperty("splitAt").GetDateTimeOffset());
        Assert.Equal(
            (3, 2, 48),
            (IntOf(result, "learningFailures"), IntOf(result, "testFailures"), IntOf(result, "normalPeriods")));
        Assert.Empty(result.GetProperty("shortages").EnumerateArray());
        Assert.Equal(100m, NumberOf(result.GetProperty("signal"), "coveragePercent"));

        // Thirteen of 24 hours with 260 V lift the mean above 230 V, eleven hours before the failure.
        Assert.Equal(230m, NumberOf(result.GetProperty("pattern"), "warningLine"));
        Assert.Equal((2, 0, 0, 11m, 11m), ScoreOf(result, "model"));

        // The limit of 250 V sees the first of these hours when it is over.
        Assert.Equal((2, 0, 0, 23m, 23m), ScoreOf(result, "limit"));

        var id = IdOf(run);
        Assert.Equal(run.ToString(), (await Planner.ReadAsync($"{PathOf(Pump)}/{id}")).ToString());
        Assert.Equal(id, IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync(PathOf(Pump))))));
        Assert.Equal(1, await CountAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'condition_pilot.created'"));
    }

    [Fact]
    public async Task AnAlarmOfTheLimitIsNoSuccessOfTheModel()
    {
        var channel = await AddHistoryAsync(hoursBefore: 2);

        var result = ResultOf(await StartedAsync(channel));

        Assert.True(IsEmpty(result, "model"));
        Assert.True(IsEmpty(result, "pattern"));
        Assert.Equal("NoDifference", TextOf(result, "modelReason"));
        Assert.Equal((2, 0, 0, 1m, 1m), ScoreOf(result, "limit"));
    }

    [Fact]
    public async Task WithoutHistoryThereIsNoNumberButWhatIsMissing()
    {
        var channel = await AddHistoryAsync(failures: [50, 70]);

        var result = ResultOf(await StartedAsync(channel));

        Assert.All(["pattern", "model", "limit"], name => Assert.True(IsEmpty(result, name)));
        Assert.Equal("ShortHistory", TextOf(result, "modelReason"));
        Assert.Equal("ShortHistory", TextOf(result, "limitReason"));
        Assert.Equal(
            [("LearningFailures", 1m, 3m), ("TestFailures", 1m, 2m)],
            result.GetProperty("shortages").EnumerateArray()
                .Select(row => (TextOf(row, "need")!, NumberOf(row, "found")!.Value, NumberOf(row, "needed")!.Value)));
    }

    [Fact]
    public async Task AGapBeforeAFailureIsNamedAndTheFailureIsMissed()
    {
        var channel = await AddHistoryAsync(hasLimit: false);
        var failure = FailureOn(80);
        await Organization.ExecuteAsync(
            "DELETE FROM org.samples WHERE channel_id = $1 AND observed_at >= $2 AND observed_at < $3",
            channel, failure.AddDays(-1), failure);

        var result = ResultOf(await StartedAsync(channel));

        Assert.Equal((1, 1, 0, 11m, 11m), ScoreOf(result, "model"));
        Assert.Equal("NoLimit", TextOf(result, "limitReason"));
        var signal = result.GetProperty("signal");
        Assert.Equal((1, HoursOfADay), (IntOf(signal, "gaps"), IntOf(signal, "hoursWithoutValues")));
        var gap = Assert.Single(signal.GetProperty("longestGaps").EnumerateArray());
        Assert.Equal(failure.AddDays(-1), gap.GetProperty("startAt").GetDateTimeOffset());
        Assert.Equal(failure, gap.GetProperty("endAt").GetDateTimeOffset());

        // The gap has made no stop of the machine.
        Assert.Equal(Failures.Length, await CountAsync("SELECT count(*) FROM org.downtimes WHERE tenant_id = $1"));
    }

    [Fact]
    public async Task ASensorThatMovedBringsNothingOfTheOtherMachine()
    {
        var first = await AddHistoryAsync();
        var moved = Start.AddDays(75);
        Assert.Equal(HttpStatusCode.OK, (await RemoveSensorAsync(first, moved)).Status);
        var other = await AddAssetAsync("P-2");
        var second = await AddVoltageChannelAsync(other, moved);

        // The values of the time after the move that had come before somebody recorded it do not count for the pump.
        var signal = ResultOf(await StartedAsync(first)).GetProperty("signal");
        Assert.Equal(
            [moved, FailureOn(80).AddHours(1)],
            signal.GetProperty("longestGaps").EnumerateArray()
                .Select(row => row.GetProperty("startAt").GetDateTimeOffset()).Order());

        // Fifteen days without the hour of the stop.
        Assert.Equal((15 * HoursOfADay) - 1, IntOf(signal, "hoursWithoutValues"));

        var result = ResultOf(await StartedAsync(second, other));
        Assert.Equal(0m, NumberOf(result.GetProperty("signal"), "coveragePercent"));
        Assert.Equal(0, IntOf(result, "learningFailures"));
        Assert.True(IsEmpty(result, "model"));

        Assert.Equal(NotFound, (await StartAsync(first, other)).Refusal);
    }

    [Fact]
    public async Task ARunChangesNoPlanNoWorkAndNoLimit()
    {
        var channel = await AddHistoryAsync();
        var plan = await PlanAsync(Daily());
        var before = await SnapshotAsync(plan);

        await StartedAsync(channel);

        Assert.Equal(before, await SnapshotAsync(plan));
    }

    [Fact]
    public async Task ARunKeepsItsInputsAndIsThereOnlyOnce()
    {
        var channel = await AddHistoryAsync();
        var exists = (HttpStatusCode.Conflict, "condition_pilot.exists");

        // Two people start the same run at the same moment.
        var answers = await Task.WhenAll(StartAsync(channel), StartAsync(channel, person: Admin));

        var made = Assert.Single(answers, row => row.Status == HttpStatusCode.Created);
        Assert.Equal(exists, Assert.Single(answers, row => row.Status != HttpStatusCode.Created).Refusal);
        Assert.Equal(exists, (await StartAsync(channel)).Refusal);

        // Later corrections of the values make another run and leave this one as it was.
        await Organization.ExecuteAsync("UPDATE org.samples SET value = 200 WHERE channel_id = $1", channel);
        Assert.Equal(
            ResultOf(made.Body).ToString(), ResultOf(await Planner.ReadAsync($"{PathOf(Pump)}/{made.Id}")).ToString());
        Assert.True(IsEmpty(ResultOf(await StartedAsync(channel)), "model"));
        Assert.Equal(2, ItemsOf(await Planner.ReadAsync(PathOf(Pump))).Count);
    }

    [Fact]
    public async Task TheTimeUntilTheRepairIsDeliveredIsNoNormalTimeAndHiddenWorkIsSaid()
    {
        var channel = await AddHistoryAsync();
        await LinkRepairAsync(FailureOn(54));
        var limited = await SignInAsync("limited-planner", Role.Planner);
        await LimitToAsync(limited.Member, "calibration");

        // The repair is still open, so the pump has not worked as usual since then.
        var all = await StartedAsync(channel);
        Assert.False(all.GetProperty("isWithoutRepairs").GetBoolean());
        Assert.Equal(0, IntOf(ResultOf(all), "testFailures"));

        Assert.Equal(NotFound, (await limited.Client.GetAsync($"{PathOf(Pump)}/{IdOf(all)}")).Refusal);
        var own = await StartedAsync(channel, person: limited.Client);
        Assert.True(own.GetProperty("isWithoutRepairs").GetBoolean());
        Assert.Equal(2, IntOf(ResultOf(own), "testFailures"));
        Assert.Equal(IdOf(own), IdOf(Assert.Single(ItemsOf(await limited.Client.ReadAsync(PathOf(Pump))))));
    }

    [Fact]
    public async Task ASensitiveRepairIsNeitherCountedNorHintedAt()
    {
        var channel = await AddHistoryAsync();
        await LinkRepairAsync(FailureOn(54));
        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", Category);

        var run = await StartedAsync(channel);

        Assert.False(run.GetProperty("isWithoutRepairs").GetBoolean());
        Assert.Equal(2, IntOf(ResultOf(run), "testFailures"));
    }

    [Fact]
    public async Task ARunThatRestsOnWorkOfAnotherSiteIsOnlyForWhoeverSeesThisWork()
    {
        var channel = await AddHistoryAsync();
        await LinkRepairAsync(FailureOn(54), await Admin.AddFacilityAsync("OLD"));
        var planner = await SignInAsync("site-planner", Role.Requester);
        await Organization.GrantAsync(planner.Member, Organization.FacilityId, Role.Planner);

        var wide = await StartedAsync(channel);

        Assert.Equal(0, IntOf(ResultOf(wide), "testFailures"));
        var empty = await planner.Client.ReadAsync(PathOf(Pump));
        Assert.Empty(ItemsOf(empty));
        Assert.Equal(0, IntOf(empty, "total"));
        Assert.Equal(NotFound, (await planner.Client.GetAsync($"{PathOf(Pump)}/{IdOf(wide)}")).Refusal);

        // The own run of this person leaves the repair out, says so, and does not meet the hidden one.
        var own = await StartedAsync(channel, person: planner.Client);
        Assert.True(own.GetProperty("isWithoutRepairs").GetBoolean());
        var seen = await planner.Client.ReadAsync(PathOf(Pump));
        Assert.Equal(IdOf(own), IdOf(Assert.Single(ItemsOf(seen))));
        Assert.Equal(1, IntOf(seen, "total"));
        Assert.Equal(2, IntOf(await Planner.ReadAsync(PathOf(Pump)), "total"));
    }

    [Fact]
    public async Task AHiddenRunWithTheSameValuesIsNotGivenAwayByARefusal()
    {
        // The repair was delivered before the stop ended, so the inputs are the same with it and without it.
        var channel = await AddHistoryAsync();
        await LinkRepairAsync(FailureOn(54), await Admin.AddFacilityAsync("OLD"), isDelivered: true);
        var planner = await SignInAsync("site-planner", Role.Requester);
        await Organization.GrantAsync(planner.Member, Organization.FacilityId, Role.Planner);
        var wide = await StartedAsync(channel);

        var own = await StartedAsync(channel, person: planner.Client);

        Assert.Equal(ResultOf(wide).ToString(), ResultOf(own).ToString());
        Assert.Equal(
            (HttpStatusCode.Conflict, "condition_pilot.exists"),
            (await StartAsync(channel, person: planner.Client)).Refusal);
    }

    [Fact]
    public async Task WorkThatBecomesSensitiveHidesTheRunsThatRestOnIt()
    {
        var channel = await AddHistoryAsync();
        await LinkRepairAsync(FailureOn(54));
        var run = IdOf(await StartedAsync(channel));
        Assert.Equal(1, IntOf(await Planner.ReadAsync(PathOf(Pump)), "total"));

        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", Category);

        Assert.Equal(0, IntOf(await Planner.ReadAsync(PathOf(Pump)), "total"));
        Assert.Equal(NotFound, (await Planner.GetAsync($"{PathOf(Pump)}/{run}")).Refusal);
    }

    [Fact]
    public async Task OnlyAPlannerOfTheSiteStartsAndReadsARun()
    {
        var channel = await AddHistoryAsync();
        var run = IdOf(await StartedAsync(channel));
        var site = await Admin.AddFacilityAsync("FAR");
        var far = await SignInAsync("far-planner", Role.Requester);
        await Organization.GrantAsync(far.Member, site, Role.Planner);
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        foreach (var (person, refusal) in new[]
        {
            (Technician, (HttpStatusCode.Forbidden, "auth.forbidden")), (far.Client, NotFound), (stranger, NotFound),
        })
        {
            Assert.Equal(refusal, (await StartAsync(channel, person: person)).Refusal);
            Assert.Equal(refusal, (await person.GetAsync(PathOf(Pump))).Refusal);
            Assert.Equal(refusal, (await person.GetAsync($"{PathOf(Pump)}/{run}")).Refusal);
        }
    }

    [Fact]
    public async Task ACounterHasNoSignalAndThePeriodHasToBeOver()
    {
        var channel = await AddVoltageChannelAsync(Pump);
        var counter = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), "counter"));

        Assert.Equal((HttpStatusCode.Conflict, "condition_pilot.no_signal"), (await StartAsync(counter)).Refusal);
        Assert.Equal("invalid", CodeOf(await StartAsync(channel, to: Today), "to"));
        Assert.Equal(
            "invalid",
            CodeOf(await StartAsync(channel, from: Today.AddDays(-1 - NewConditionPilot.LongestDays)), "from"));
    }

    private static string PathOf(Guid asset) => $"assets/{asset}/condition-pilots";

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    private static int IntOf(JsonElement row, string name) => row.GetProperty(name).GetInt32();

    private static JsonElement ResultOf(JsonElement run) => run.GetProperty("result");

    /// <summary>Found, missed, false alarms, the shortest and the middle time from a warning to its failure.</summary>
    private static (int Found, int Missed, int FalseAlarms, decimal? Shortest, decimal? Median) ScoreOf(
        JsonElement result, string rule)
    {
        var score = result.GetProperty(rule);
        return (
            IntOf(score, "found"), IntOf(score, "missed"), IntOf(score, "falseAlarms"),
            NumberOf(score, "shortestLeadHours"), NumberOf(score, "medianLeadHours"));
    }

    private DateTimeOffset FailureOn(int day) => Start.AddDays(day).AddHours(12);

    /// <summary>The failures, a value for each hour and a limit of 250 V.</summary>
    private async Task<Guid> AddHistoryAsync(int[]? failures = null, int hoursBefore = HoursOfADay, bool hasLimit = true)
    {
        foreach (var day in failures ?? Failures)
        {
            var stopped = await Technician.PostAsync($"assets/{Pump}/downtimes", new
            {
                isPlanned = false,
                startedAt = FailureOn(day),
                endedAt = FailureOn(day).AddHours(1),
                reason = "The bearing is hot.",
            });
            Assert.True(stopped.Status == HttpStatusCode.Created, $"{stopped.Status} {stopped.Body}");
        }

        var channel = await AddVoltageChannelAsync(Pump, hasLimit: hasLimit);
        await Organization.ExecuteAsync(
            Fill, Organization.Id, channel, Start, Start.AddDays(Days), Pump, hoursBefore);
        return channel;
    }

    private async Task<Guid> AddVoltageChannelAsync(Guid asset, DateTimeOffset? installedAt = null, bool hasLimit = false)
    {
        var measurement = await AddMeasurementAsync(asset: asset);
        if (hasLimit)
        {
            await AddLimitAsync(measurement, Above(Highest));
            await Organization.ExecuteAsync(
                "UPDATE org.measurement_limits SET valid_from = $2 WHERE meter_id = $1", measurement, Start);
        }

        return await AddChannelAsync(ChannelOf(measurement, "volt", Voltage, Volt, installedAt: installedAt));
    }

    /// <summary>Work for the downtime that began at a time. It is still open, or it was delivered at this time.</summary>
    private async Task LinkRepairAsync(DateTimeOffset stop, Guid? site = null, bool isDelivered = false)
    {
        var created = await Planner.PostAsync("work-orders", new
        {
            facilityId = site ?? Organization.FacilityId,
            workTypeId = await TypeOfAsync("corrective"),
            categoryId = Category,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assetId = site is null ? Pump : (Guid?)null,
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        await Organization.ExecuteAsync(
            "UPDATE org.downtimes SET work_order_id = $2 WHERE asset_id = $1 AND started_at = $3", Pump, created.Id, stop);
        if (isDelivered)
        {
            await Organization.ExecuteAsync(
                "UPDATE org.work_orders SET status = 'Closed', submitted_at = $2, closed_at = $2 WHERE id = $1",
                created.Id, stop);
        }
    }

    private Task<Answer> StartAsync(
        Guid channel, Guid? asset = null, OrganizationClient? person = null, DateOnly? from = null, DateOnly? to = null) =>
        (person ?? Planner).PostAsync(PathOf(asset ?? Pump), new
        {
            channelId = channel,
            from = Text(from ?? Today.AddDays(-Days)),
            to = Text(to ?? Today.AddDays(-1)),
        });

    private async Task<JsonElement> StartedAsync(Guid channel, Guid? asset = null, OrganizationClient? person = null)
    {
        var answer = await StartAsync(channel, asset, person);
        Assert.True(answer.Status == HttpStatusCode.Created, $"{answer.Status} {answer.Body}");
        return answer.Body;
    }

    private async Task<string> SnapshotAsync(Guid plan) => string.Join(
        '|', await ReadPlanAsync(plan),
        await CountAsync("SELECT count(*) FROM org.work_orders WHERE tenant_id = $1"),
        await CountAsync("SELECT count(*) FROM org.measurement_limits WHERE tenant_id = $1"),
        await CountAsync("SELECT count(*) FROM org.interval_proposals WHERE tenant_id = $1"));
}
