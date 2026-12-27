using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ReliabilityTests(DatabaseFixture database) : DowntimeTestBase(database)
{
    /// <summary>Midnight in Berlin before the day on which the clock goes forward, so that day has 23 hours.</summary>
    private static readonly DateTimeOffset ShortDay = new(2026, 3, 28, 23, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ADowntimePastMidnightIsCutToTheDaysOfTheSite()
    {
        var asset = await AddAssetAsync("B-1", await AddSiteAsync("BER", "Europe/Berlin"));
        await RecordAsync(Stop(ShortDay.AddDays(-5), ShortDay.AddDays(-5).AddHours(1), isPlanned: true), asset);
        await RecordAsync(Stop(ShortDay.AddHours(-3), ShortDay.AddHours(2)), asset);

        var before = await FiguresAsync(asset, "2026-03-28", "2026-03-28");
        var after = await FiguresAsync(asset, "2026-03-29", "2026-03-29");
        var both = await FiguresAsync(asset, "2026-03-28", "2026-03-29");

        Assert.Equal("Europe/Berlin", TextOf(after, "timeZone"));
        Assert.Equal(ShortDay, after.GetProperty("observedFrom").GetDateTimeOffset());
        Assert.Equal(ShortDay.AddHours(23), after.GetProperty("observedTo").GetDateTimeOffset());
        Assert.Equal((3.0, 1), (Hours(before, "standingHours"), Failures(before)));
        Assert.Equal((2.0, 0), (Hours(after, "standingHours"), Failures(after)));
        Assert.Equal((5.0, 1), (Hours(both, "standingHours"), Failures(both)));
        Assert.Equal(24 + 23 - 5, Hours(both, "hoursBetweenFailures"), 1e-6);
        Assert.Equal(JsonValueKind.Null, after.GetProperty("hoursBetweenFailures").ValueKind);
    }

    [Fact]
    public async Task OverlappingDowntimesCountOnce()
    {
        var day = new DateTimeOffset(2026, 5, 4, 0, 0, 0, TimeSpan.Zero);
        await RecordAsync(Stop(day.AddHours(10), day.AddHours(14)));
        await RecordAsync(Stop(day.AddHours(13), day.AddHours(15)));
        await RecordAsync(Stop(day.AddHours(12), day.AddHours(16), isPlanned: true));

        var details = await Planner.ReadAsync($"assets/{Pump}/reliability?from=2026-05-04&to=2026-05-05");
        var figures = details.GetProperty("figures");

        Assert.Equal(6, Hours(figures, "standingHours"), 1e-6);
        Assert.Equal(5, Hours(figures, "unplannedHours"), 1e-6);
        Assert.Equal(1, Failures(figures));
        Assert.Equal(
            ["UnplannedStop", "PlannedStop", "Running"],
            details.GetProperty("stretches").EnumerateArray().Select(row => TextOf(row, "condition")));
    }

    [Fact]
    public async Task ADowntimeDoesNotChangeTheRepairTime()
    {
        var work = await AddWorkOnAsync(Pump, Member);
        await FinishAsync(work, minutes: 90);
        var before = await RepairTimeAsync();

        await RecordAsync(new Dictionary<string, object?>(Stop(Now.AddHours(-20), Now.AddHours(-1)))
        {
            ["workOrderId"] = work,
        });

        Assert.Equal(1, before.GetProperty("count").GetInt32());
        Assert.Equal(1.5, before.GetProperty("averageHours").GetDouble(), 0.05);
        Assert.Equal(before.GetRawText(), (await RepairTimeAsync()).GetRawText());
    }

    [Fact]
    public async Task MaintenanceOnARunningMachineAddsNoDowntime()
    {
        await RecordAsync(Stop(Now.AddHours(-2), Now.AddHours(-1)));
        var day = Today.AddDays(1);
        var plan = await PlanAsync(Daily());
        await GoToAsync(At(day));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        await GoToAsync(At(day, Noon));
        var before = await FiguresAsync(Pump, Text(day.AddDays(-2)), Text(day));

        await FinishAsync(work, minutes: 60);
        var after = await FiguresAsync(Pump, Text(day.AddDays(-2)), Text(day));

        Assert.Equal(1, Hours(before, "standingHours"), 1e-3);
        Assert.Equal(Hours(before, "standingHours"), Hours(after, "standingHours"));
        Assert.Equal((1, 0), Maintenance(before));
        Assert.Equal((1, 1), Maintenance(after));
        Assert.Equal(1, after.GetProperty("maintenance").GetProperty("share").GetDouble());
        Assert.Single(ItemsOf(await Technician.ReadAsync(DowntimesOf(Pump))));
    }

    [Fact]
    public async Task ThePlannedMaintenanceLeavesOutSensitiveWorkOfOthers()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = await AddCategoryAsync("Private");
        Assert.Equal(
            HttpStatusCode.OK,
            (await MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member))).Status);
        var plan = await PlanAsync(Daily());
        var day = Today.AddDays(1);
        await GoToAsync(At(day));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        await GoToAsync(At(day, Noon));
        var other = new OrganizationClient(await Api.SignInAsync(Organization, handler.Email), Organization);
        var address = $"assets/{Pump}/reliability?from={Text(day)}&to={Text(day)}";
        Assert.Equal((1, 0), Maintenance(await FiguresAsync(Pump, Text(day), Text(day))));

        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET category_id = $2, status = 'Closed', closed_at = created_at WHERE id = $1",
            work, category);
        var hidden = await FiguresAsync(Pump, Text(day), Text(day));
        var seen = (await other.ReadAsync(address)).GetProperty("figures");

        // Neither done nor late: both would tell that there is work, and in which state.
        Assert.Equal((0, 0), Maintenance(hidden));
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("maintenance").GetProperty("share").ValueKind);
        Assert.Equal((1, 1), Maintenance(seen));
    }

    /// <summary>With work its type decides, and before there is work the one that the plan promises.</summary>
    [Fact]
    public async Task ThePlannedMaintenanceLeavesOutTypesOutsideTheLimit()
    {
        var limited = await SignInAsync("limited", Role.Planner);
        var plan = await PlanAsync(Daily());
        var day = Today.AddDays(1);
        await GoToAsync(At(day));
        await SweepAsync();
        Assert.Single(await WorkOfAsync(plan));
        await GoToAsync(At(day, Noon));
        var person = new OrganizationClient(await Api.SignInAsync(Organization, limited.Email), Organization);
        Assert.Equal((1, 0), await SeenAsync());

        await LimitToAsync(limited.Member, "calibration");
        Assert.Equal((0, 0), await SeenAsync());

        await Organization.ExecuteAsync(
            "UPDATE org.maintenance_occurrences SET state = 'Missed', work_order_id = NULL WHERE plan_id = $1", plan);
        Assert.Equal((0, 0), await SeenAsync());
        Assert.Equal((1, 0), Maintenance(await FiguresAsync(Pump, Text(day), Text(day))));

        async Task<(int Due, int Done)> SeenAsync() => Maintenance(
            (await person.ReadAsync($"assets/{Pump}/reliability?from={Text(day)}&to={Text(day)}")).GetProperty("figures"));
    }

    [Fact]
    public async Task NothingCountsBeforeTheDayOfCommissioning()
    {
        var asset = await AddAssetAsync("B-1", await AddSiteAsync("BER", "Europe/Berlin"));
        await RecordAsync(Stop(ShortDay.AddDays(-5), ShortDay.AddDays(-5).AddHours(1)), asset);
        await RecordAsync(Stop(ShortDay.AddHours(-1), ShortDay.AddHours(2)), asset);
        await Organization.ExecuteAsync(
            "UPDATE org.assets SET installed_on = $2 WHERE id = $1", asset, new DateOnly(2026, 3, 29));

        var figures = await FiguresAsync(asset, "2026-03-20", "2026-03-31");

        // The range and the first record begin earlier.
        Assert.Equal(ShortDay, figures.GetProperty("observedFrom").GetDateTimeOffset());
        Assert.Equal((2.0, 0), (Hours(figures, "standingHours"), Failures(figures)));
    }

    [Fact]
    public async Task NothingCountsAfterAnAssetWasTakenOutOfUse()
    {
        await RecordAsync(Stop(Now.AddHours(-2)));
        var asset = await Planner.ReadAsync($"assets/{Pump}");
        var moment = Now;
        var closed = await Planner.PostAsync(
            $"assets/{Pump}/deactivate", new { version = asset.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, closed.Status);
        await GoToAsync(moment.AddDays(2));

        var figures = await FiguresAsync(Pump);

        // The downtime has no end, and the range goes on until now.
        Assert.Equal(moment, figures.GetProperty("observedTo").GetDateTimeOffset(), TimeSpan.FromMinutes(1));
        Assert.Equal(2, Hours(figures, "standingHours"), 0.05);
    }

    [Fact]
    public async Task TheAgeIsUnknownWithoutTheDayOfCommissioning()
    {
        var known = await AddAssetAsync("P-2");
        await Organization.ExecuteAsync(
            "UPDATE org.assets SET installed_on = $2 WHERE id = $1", known, Today.AddDays(-400));

        var without = await FiguresAsync(Pump);
        var with = await FiguresAsync(known);

        Assert.Equal(JsonValueKind.Null, without.GetProperty("commissionedOn").ValueKind);
        Assert.Equal(JsonValueKind.Null, without.GetProperty("ageInDays").ValueKind);
        Assert.Equal(400, with.GetProperty("ageInDays").GetInt32());
    }

    [Fact]
    public async Task WithoutARecordThereIsNoFigure()
    {
        var details = await Planner.ReadAsync($"assets/{Pump}/reliability");
        var figures = details.GetProperty("figures");

        Assert.False(figures.GetProperty("isRecorded").GetBoolean());
        foreach (var name in new[] { "standingHours", "unplannedHours", "failures", "hoursBetweenFailures" })
        {
            Assert.Equal(JsonValueKind.Null, figures.GetProperty(name).ValueKind);
        }

        Assert.Equal(JsonValueKind.Null, figures.GetProperty("maintenance").GetProperty("share").ValueKind);
        Assert.Empty(details.GetProperty("stretches").EnumerateArray());
    }

    [Fact]
    public async Task ADowntimeThatIsGoingOnCountsUntilNow()
    {
        await RecordAsync(Stop(Now.AddHours(-2)));

        Assert.Equal(2, Hours(await FiguresAsync(Pump), "standingHours"), 0.05);
    }

    [Fact]
    public async Task TheReportNamesTheCriticalAssetsOnly()
    {
        var critical = await AddAssetAsync("P-2");
        await Organization.ExecuteAsync("UPDATE org.assets SET criticality = 'Critical' WHERE id = $1", critical);
        await RecordAsync(Stop(Now.AddHours(-3), Now.AddHours(-1)), critical);
        await RecordAsync(Stop(Now.AddHours(-3), Now.AddHours(-1)));

        var row = Assert.Single(ItemsOf(await Planner.ReadAsync("reports/critical-assets")));
        var elsewhere = await Planner.ReadAsync($"reports/critical-assets?facilityId={Guid.NewGuid()}");
        var requester = (await SignInAsync("asks", Role.Requester)).Client;

        Assert.Equal("P-2", TextOf(row.GetProperty("asset"), "code"));
        Assert.Equal(2, Hours(row.GetProperty("figures"), "standingHours"), 1e-3);
        Assert.Empty(ItemsOf(elsewhere));
        Assert.Equal(NotAllowed, (await requester.GetAsync("reports/critical-assets")).Refusal);
    }

    private static double Hours(JsonElement figures, string name) => figures.GetProperty(name).GetDouble();

    private static int Failures(JsonElement figures) => figures.GetProperty("failures").GetInt32();

    private static (int Due, int Done) Maintenance(JsonElement figures)
    {
        var maintenance = figures.GetProperty("maintenance");
        return (maintenance.GetProperty("due").GetInt32(), maintenance.GetProperty("done").GetInt32());
    }

    private async Task<JsonElement> FiguresAsync(Guid asset, string? from = null, string? to = null) =>
        (await Planner.ReadAsync(
            $"assets/{asset}/reliability" + (from is null ? string.Empty : $"?from={from}&to={to}")))
        .GetProperty("figures");

    private async Task<JsonElement> RepairTimeAsync() =>
        (await Planner.ReadAsync("dashboard?from=2026-01-01")).GetProperty("repairTime");

    /// <summary>The technician who records the downtimes works at the new site, too.</summary>
    private async Task<Guid> AddSiteAsync(string code, string timeZone)
    {
        var created = await Planner.PostAsync("locations", new { kind = "Facility", code, name = code, timeZone });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        await Organization.GrantAsync(Member, created.Id, Role.Technician);
        return created.Id;
    }
}
