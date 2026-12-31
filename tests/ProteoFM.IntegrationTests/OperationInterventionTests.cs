using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>V02 to V04, V06 and A13: the views from which a manager steps in.</summary>
public sealed class OperationInterventionTests(DatabaseFixture database) : OperationTestBase(database)
{
    [Fact]
    public async Task MaintenanceMeasurementInspectionAndFaultAreFourGroupsAtEachPlace()
    {
        var hall = (await SucceedAsync(
            Admin.PostAsync("locations", new { kind = "Building", code = "HALL", name = "Hall", parentId = Organization.FacilityId }),
            System.Net.HttpStatusCode.Created)).Id;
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
