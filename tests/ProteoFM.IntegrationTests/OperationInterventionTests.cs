using ProteoFM.IntegrationTests.Support;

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

    private static (decimal? Works, decimal? Open, decimal? Completed) StatesOf(OperationSheetRow row) =>
        (row.Value("Works"), row.Value("Open"), row.Value("Completed"));
}
