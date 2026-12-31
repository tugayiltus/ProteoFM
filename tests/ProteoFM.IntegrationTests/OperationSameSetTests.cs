using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>V01 to V08, A13 and A21 rest on one set of works, whoever reads them and in whatever form.</summary>
public sealed class OperationSameSetTests(DatabaseFixture database) : OperationTestBase(database)
{
    private const string Title = "Secret pump";
    private const int LateEvening = (23 * 60) + 30;
    private static readonly string[] WorkViews = ["V01", "V02", "V03", "V04", "V06", "A13"];

    [Fact]
    public async Task ASensitiveCategoryIsInNoCountNoRowAndNoFile()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        await AddHeldFaultAsync();
        Assert.Equal(Title, Assert.Single((await planner.OperationAsync("A13")).Rows).Text("Title"));

        await SucceedAsync(MakeSensitiveAsync(Category, await CreateTeamAsync(Member)));

        await CheckNothingAsync(planner);
    }

    [Fact]
    public async Task AKindOfWorkThatTheReaderMayNotSeeIsInNoCountNoRowAndNoFile()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        await AddHeldFaultAsync();
        Assert.Equal(1m, (await planner.Client.OperationAsync("V03")).Totals.Value("Faults"));

        await LimitToAsync(planner.Member, "preventive");

        await CheckNothingAsync(planner.Client);
    }

    [Fact]
    public async Task OnePageTheWholeTableAndTheFileHoldTheSameRowsAndTotals()
    {
        await AddHeldFaultAsync();
        await AddWorkAsync();
        await SpendAsync(await AddClosedAsync(more: new { assetId = Machine }), Member, 30);

        foreach (var id in OperationViews.Ids.Where(id => !id.StartsWith("OP", StringComparison.Ordinal)))
        {
            var whole = await Admin.OperationAsync(id);
            var page = await Admin.ReadAsync($"reports/operations/{id}?pageSize=1");
            Assert.Equal(whole.View.GetProperty("totals").GetRawText(), page.GetProperty("totals").GetRawText());
            Assert.Equal(whole.Rows.Count, page.GetProperty("rows").GetProperty("total").GetInt32());
            Assert.Equal(whole.Rows.Count, (await FileAsync(Admin, id)).Length - 1);
        }
    }

    [Fact]
    public async Task AFaultBelongsToTheDayOfItsOwnSite()
    {
        var yesterday = Today.AddDays(-1);
        var berlin = await AddSiteAsync("Europe/Berlin");
        var type = await TypeOfAsync("corrective");
        foreach (var site in new[] { Organization.FacilityId, berlin })
        {
            await PlaceAsync(await AddWorkAsync(new { facilityId = site, workTypeId = type }), At(yesterday, LateEvening));
        }

        // Half past eleven in the evening here is already the next day there.
        Assert.Equal((1m, 0m), (await FaultsAsync(Organization.FacilityId, yesterday), await FaultsAsync(berlin, yesterday)));
        Assert.Equal((0m, 1m), (await FaultsAsync(Organization.FacilityId, Today), await FaultsAsync(berlin, Today)));

        async Task<decimal?> FaultsAsync(Guid site, DateOnly day) => (await Admin.OperationAsync(
            "V03", $"&facilityId={site}&from={Text(day)}&to={Text(day)}")).Totals.Value("Faults");
    }

    private static async Task CheckNothingAsync(OrganizationClient reader)
    {
        foreach (var id in WorkViews)
        {
            var view = await reader.OperationAsync(id);
            Assert.All(view.Rows.Append(view.Totals), row => Assert.All(
                view.Counts, count => Assert.Equal(0m, row.Value(count) ?? 0m)));
            Assert.All(await FileAsync(reader, id), line => Assert.DoesNotContain(Title, line, StringComparison.Ordinal));
        }

        Assert.Empty((await reader.OperationAsync("A13")).Rows);
    }

    private static async Task<string[]> FileAsync(OrganizationClient reader, string id) =>
        Encoding.UTF8.GetString(await reader.ReadBytesAsync($"reports/operations/{id}/export?format=Csv&language=en"))
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private async Task AddHeldFaultAsync()
    {
        var work = await AddWorkAsync(new
        {
            title = Title,
            categoryId = Category,
            workTypeId = await TypeOfAsync("corrective"),
            assetId = Machine,
            assignment = new { assigneeId = Member },
        });
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "hold", version => new { version, reason = "Parts" });
    }
}
