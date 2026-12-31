using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>V02 to V04, V06 and A13: the views from which a manager steps in.</summary>
public sealed class OperationInterventionTests(DatabaseFixture database) : OperationTestBase(database)
{
    [Fact]
    public async Task MaintenanceMeasurementInspectionAndFaultAreFourGroupsAtEachPlace()
    {
        var hall = (await SucceedAsync(
            Admin.PostAsync("locations", new { kind = "Building", code = "HALL", name = "Hall", parentId = Organization.FacilityId }),
            HttpStatusCode.Created)).Id;
        var groups = new Dictionary<string, string>
        {
            ["preventive"] = "WorkOfMaintenance",
            ["calibration"] = "WorkOfMeasurement",
            ["inspection"] = "WorkOfInspection",
            ["corrective"] = "WorkOnFault",
            ["general"] = "OtherWork",
        };
        foreach (var key in groups.Keys)
        {
            await AddWorkAsync(new { workTypeId = await TypeOfAsync(key), locationId = hall });
        }

        await AddWorkAsync(new { workTypeId = await TypeOfAsync("emergency") });

        var view = await Admin.OperationAsync("V02");

        Assert.Equal(
            groups.Values.Append("WorkOnFault").Order(), view.Rows.Select(row => row.Term("WorkGroup")!).Order());
        Assert.Equal(5, view.Rows.Count(row => row.Text("Building") == "Hall"));
        Assert.All(view.Rows, row => Assert.Equal((1m, 1m, 0m), StatesOf(row)));
        Assert.Equal((6m, 6m, 0m), StatesOf(view.Totals));
        Assert.Equal((1m, 1m, 0m), StatesOf((await Admin.OperationAsync(
            "V02", $"&workTypeId={await TypeOfAsync("calibration")}")).Totals));
    }

    [Fact]
    public async Task ReopeningPlannedRepeatAndNewFaultStayApart()
    {
        var plan = await PlanAsync(Daily());
        await GoToAsync(At(Today.AddDays(1), Noon));
        await SweepAsync();
        var planned = Assert.Single(await WorkOfAsync(plan));
        var first = await AddFaultAsync();
        await AssignAsync(first, Member);
        for (var round = 0; round < 2; round++)
        {
            await ActAsync(Technician, first, "start");
            Api.Clock.Advance(TimeSpan.FromMinutes(1));
            await ActAsync(Technician, first, "submit", version => new { version, solution = "New seal." });
            await ActAsync(Admin, first, "close");
            await ActAsync(Admin, first, "reopen", version => new { version, reason = "It drips again." });
        }

        var second = await AddFaultAsync();

        var view = await Admin.OperationAsync("V03");

        // The plan greases the same pump in the same category, so everything stands in one row and still does not mix.
        var row = Assert.Single(view.Rows);
        Assert.Equal((2m, 1m, 1m, 1m, 2m), (
            row.Value("Faults"), row.Value("RepeatedFaults"), row.Value("PlannedRepeats"), row.Value("Reopened"),
            row.Value("Reopenings")));
        Assert.Equal("Machines", row.Text("FaultKind"));
        Assert.Equal([planned], await WorksAsync("PlannedRepeats"));
        Assert.Equal([second], await WorksAsync("RepeatedFaults"));
        Assert.Equal([first], await WorksAsync("Reopened"));

        async Task<IEnumerable<Guid>> WorksAsync(string figure) =>
            ItemsOf((await Admin.TryWorksAsync("V03", figure, row.Key)).Body).Select(work => work.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task AnEarlierFaultCountsOnlyInsideTheDaysThatTheOrganizationSet()
    {
        var day = $"&from={Text(Today)}&to={Text(Today)}";
        await AddClosedAsync(Now.AddDays(-30), await FaultAsync());
        await AddFaultAsync();

        Assert.Equal((1m, 0m), CountsOf(await Admin.OperationAsync("V03", day)));
        Assert.Equal(["repeatDays"], (await SetDaysAsync(0)).Fields);
        Assert.Equal(["repeatDays"], (await SetDaysAsync(366)).Fields);
        Assert.Equal(HttpStatusCode.OK, (await SetDaysAsync(40)).Status);
        Assert.Equal((1m, 1m), CountsOf(await Admin.OperationAsync("V03", day)));
        Assert.Equal(40, (await Admin.TryOperationAsync("V03", day)).Body.GetProperty("repeatDays").GetInt32());

        // Somebody with an older client does not take the number back.
        Assert.Equal(HttpStatusCode.OK, (await SetDaysAsync(null)).Status);
        Assert.Equal(40, (await Admin.ReadAsync("settings")).GetProperty("repeatDays").GetInt32());
        Assert.Equal(JsonValueKind.Null, (await Admin.TryOperationAsync("V04")).Body.GetProperty("repeatDays").ValueKind);

        static (decimal? Faults, decimal? Repeated) CountsOf(OperationSheet view) =>
            (view.Totals.Value("Faults"), view.Totals.Value("RepeatedFaults"));
    }

    [Fact]
    public async Task AFaultWithoutAnAssetOrAKindIsNotCalledAFirstOne()
    {
        await AddWorkAsync(new { workTypeId = await TypeOfAsync("corrective") });

        var row = Assert.Single((await Admin.OperationAsync("V03")).Rows);

        Assert.Equal((1m, "NoFaultKind"), (row.Value("Faults"), row.Gap("RepeatedFaults")));
    }

    [Fact]
    public async Task ALateWorkShowsItsFirstAndItsPresentTargetWithTheTimeThatIsLeft()
    {
        var work = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await DueAsync(work, Now.AddDays(1));
        await ActAsync(Admin, work, "postpone", version => new { version, until = Now.AddHours(2) });
        await DueAsync(work, Now.AddMinutes(-90));
        var open = await AddWorkAsync();
        var fine = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await DueAsync(fine, Now.AddDays(3));
        await AddClosedAsync();

        var view = await Admin.OperationAsync("V04");

        // The late one comes first. Work with somebody and with time is not here.
        Assert.Equal([work.ToString(), open.ToString()], view.Rows.Select(row => row.Key));
        var (late, unassigned) = (view.Rows[0], view.Rows[1]);
        Assert.Equal((Now.AddDays(1), Now.AddMinutes(-90)), (late.At("FirstDueAt"), late.At("DueAt")));
        Assert.Equal((-90m, 1m, 0m, EmailOf("tech")), (
            late.Value("LeftMinutes"), late.Value("Late"), late.Value("Unassigned"), late.Text("Person")));
        Assert.Equal(("NoTarget", "NoTarget", "NoTarget"), (
            unassigned.Gap("FirstDueAt"), unassigned.Gap("DueAt"), unassigned.Gap("LeftMinutes")));
        Assert.Equal((0m, 1m), (unassigned.Value("Late"), unassigned.Value("Unassigned")));
        Assert.Equal((2m, 1m, 1m), (
            view.Totals.Value("Works"), view.Totals.Value("Late"), view.Totals.Value("Unassigned")));
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        Assert.Equal("NoRight", (await planner.OperationAsync("V04")).Rows[0].Gap("Person"));
    }

    [Fact]
    public async Task MaintenanceKeepsTheTargetOfItsPlanAsTheFirstOne()
    {
        var first = Today.AddDays(1);
        var plan = await PlanAsync(Daily());
        await SucceedAsync(MoveAsync(plan, first, first, Noon));
        await GoToAsync(At(first, Noon + 30));
        await SweepAsync();
        var work = (await WorkOfAsync(plan))[0];

        var row = (await Admin.OperationAsync("V04")).Rows.Single(row => row.Key == work.ToString());

        Assert.Equal((At(first), At(first, Noon), -30m), (row.At("FirstDueAt"), row.At("DueAt"), row.Value("LeftMinutes")));
    }

    [Fact]
    public async Task TheShareOfLateWorksStandsBesideAsManyDaysBeforeWithItsNumberOfWorks()
    {
        var days = $"&from={Text(Today.AddDays(-2))}&to={Text(Today.AddDays(-1))}";
        var end = At(Today, 0);
        // Now: one of two is late, and a third one has no target. Before: one of one was late.
        await SetAsync(await AddClosedAsync(end.AddHours(-1)), end.AddDays(-1), end.AddHours(-2));
        await SetAsync(await AddClosedAsync(end.AddHours(-1)), end.AddDays(-1), end.AddDays(5));
        await SetAsync(await AddClosedAsync(end.AddHours(-1)), end.AddDays(-1), null);
        await SetAsync(await AddClosedAsync(end.AddDays(-3)), end.AddDays(-4), end.AddDays(-3).AddHours(-1));
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET department_id = $1 WHERE tenant_id = $2", Department, Organization.Id);

        var view = await Admin.OperationAsync("V06", days);

        Assert.All([Assert.Single(view.Rows), view.Totals], row =>
        {
            Assert.Equal((3m, 2m, 1m, 50m), (
                row.Value("Works"), row.Value("WithTarget"), row.Value("Late"), row.Value("LateRate")));
            Assert.Equal((1m, 100m, -50m), (
                row.Value("PreviousWorks"), row.Value("PreviousLateRate"), row.Value("RateDifference")));
        });
        Assert.Equal(1, (await Admin.TryWorksAsync("V06", "PreviousWorks", null, days)).Body.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task WithoutWorkBeforeThereIsNoShareAndNoDifference()
    {
        await DueAsync(await AddWorkAsync(), Now.AddDays(1));

        var totals = (await Admin.OperationAsync("V06", $"&from={Text(Today)}&to={Text(Today)}")).Totals;

        Assert.Equal((0m, 0m), (totals.Value("LateRate"), totals.Value("PreviousWorks")));
        Assert.Equal(("NoSamples", "NoSamples"), (totals.Gap("PreviousLateRate"), totals.Gap("RateDifference")));
    }

    [Fact]
    public async Task APausedWorkShowsItsAgeReasonLastActionPersonAndAllItsWaiting()
    {
        var work = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await ActAsync(Admin, work, "postpone", version => new { version, until = Now.AddMinutes(30) });
        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        await using (var worker = CreateWorker())
        {
            await worker.GetRequiredService<DueSweep>().RunAsync(Token);
        }

        await ActAsync(Technician, work, "start");
        await HoldAsync(work, "Access", null);
        Api.Clock.Advance(TimeSpan.FromMinutes(20));
        await ActAsync(Technician, work, "resume");
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var since = Now;
        await HoldAsync(work, "Parts", "Waiting for a seal.");
        Api.Clock.Advance(TimeSpan.FromMinutes(40));
        await AddWorkAsync();

        var view = await Admin.OperationAsync("A13");

        var row = Assert.Single(view.Rows);
        Assert.Equal(
            ("HeldForParts", "Waiting for a seal.", since, 40m, 90m),
            (row.Term("HoldReason"), row.Text("Reason"), row.At("PausedAt"), row.Value("PausedMinutes"),
                row.Value("TotalWaitingMinutes")));
        Assert.Equal(
            ("ActionPaused", since, EmailOf("tech"), 1m),
            (row.Term("LastAction"), row.At("LastActionAt"), row.Text("Person"), row.Value("Works")));
        Assert.Equal((1m, 90m), (view.Totals.Value("Works"), view.Totals.Value("TotalWaitingMinutes")));
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        Assert.Equal("NoRight", (await planner.OperationAsync("A13")).Rows[0].Gap("Person"));
        Assert.Equal(["status"], (await Admin.TryOperationAsync("A13", "&status=OnHold")).Fields);

        await ActAsync(Technician, work, "resume");
        Assert.Empty((await Admin.OperationAsync("A13")).Rows);
    }

    [Fact]
    public async Task WorkThatGoesToSomebodyElseIsNoLongerPaused()
    {
        var work = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await ActAsync(Technician, work, "start");
        await HoldAsync(work, "Access", null);
        Api.Clock.Advance(TimeSpan.FromMinutes(6));
        await AssignAsync(work, Member, await CreateTeamAsync(Member));
        Api.Clock.Advance(TimeSpan.FromMinutes(4));

        // Another team alone changes nothing: the same person still waits.
        Assert.Equal(10m, Assert.Single((await Admin.OperationAsync("A13")).Rows).Value("PausedMinutes"));
        await AssignAsync(work, (await SignInAsync("second", Role.Technician)).Member);
        Assert.Empty((await Admin.OperationAsync("A13")).Rows);
        Api.Clock.Advance(TimeSpan.FromMinutes(10));
        await AssignAsync(work, Member);
        await ActAsync(Technician, work, "start");
        await HoldAsync(work, "Vendor", null);
        Api.Clock.Advance(TimeSpan.FromMinutes(7));

        var row = Assert.Single((await Admin.OperationAsync("A13")).Rows);

        // The time as assigned work is no waiting of a pause.
        Assert.Equal((7m, 17m), (row.Value("PausedMinutes"), row.Value("TotalWaitingMinutes")));
    }

    private Task<Answer> HoldAsync(Guid work, string reason, string? note) =>
        ActAsync(Technician, work, "hold", version => new { version, reason, note });

    private async Task<object> FaultAsync() =>
        new { workTypeId = await TypeOfAsync("corrective"), assetId = Pump, categoryId = Category };

    private async Task<Guid> AddFaultAsync() => await AddWorkAsync(await FaultAsync());

    private async Task<Answer> SetDaysAsync(int? repeatDays)
    {
        var settings = await Admin.ReadAsync("settings");
        return await Admin.PutAsync("settings", new
        {
            name = TextOf(settings, "name"),
            defaultLocale = TextOf(settings, "defaultLocale"),
            timeZone = TextOf(settings, "timeZone"),
            version = settings.GetProperty("version").GetInt32(),
            repeatDays,
        });
    }

    private Task<object?> DueAsync(Guid work, DateTimeOffset due) =>
        Organization.ExecuteAsync("UPDATE org.work_orders SET due_at = $2 WHERE id = $1", work, due);

    private async Task SetAsync(Guid work, DateTimeOffset createdAt, DateTimeOffset? due)
    {
        await PlaceAsync(work, createdAt);
        if (due is { } known)
        {
            await DueAsync(work, known);
        }
    }

    private static (decimal? Works, decimal? Open, decimal? Completed) StatesOf(OperationSheetRow row) =>
        (row.Value("Works"), row.Value("Open"), row.Value("Completed"));
}
