using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What holds for each report: no data, two sites, a lost right and a range that makes no sense.</summary>
public sealed class ReportCatalogueTests(DatabaseFixture database) : ReportTestBase(database)
{
    private const int Reports = 44;
    private const string HealthRisk = "health_risk";

    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task EveryReportWithoutDataSaysSoAndNeverGivesAShareOfZero()
    {
        var open = (await ListAsync(Admin)).Where(report => TextOf(report, "obstacle") is null).ToList();
        Assert.Equal(Reports, open.Count);

        foreach (var report in open)
        {
            var id = TextOf(report, "id")!;
            var read = await Admin.ReportAsync(id);
            Assert.True(read.Rows.Count == 0, id);
            if (TextOf(report, "unit") is "Quantity" or "Money")
            {
                Assert.True(read.Totals.Count == 0, id);
                continue;
            }

            Assert.True(read.Value == (TextOf(report, "fold") == "Sum" ? 0 : null), $"{id}: {read.Value}");
        }
    }

    [Fact]
    public async Task TheHealthRiskStandsInTheCatalogueWithItsReasonAndWithoutNumbers()
    {
        var report = Assert.Single(await ListAsync(Admin), row => TextOf(row, "id") == HealthRisk);

        Assert.Equal("NotKept", TextOf(report, "obstacle"));
        Assert.Equal(
            (HttpStatusCode.Conflict, "report.unavailable"), Of(await Admin.GetAsync(PathOf(HealthRisk))));
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), Of(await Admin.GetAsync(PathOf("R45"))));
    }

    [Fact]
    public async Task AReaderOfOneSiteGetsItsRowsOnly()
    {
        var far = await AddSiteAsync("FAR");
        await AddWorkAsync(Organization.FacilityId, "Near");
        await AddWorkAsync(far, "Far one");
        await AddWorkAsync(far, "Far two");
        var reader = await AddPersonAsync("near", Role.Planner);

        var all = await Admin.ReportAsync("R01", "&dimension=Site");
        Assert.Equal(3, all.Value);
        Assert.Equal(
            [2m, 1m],
            all.Body.GetProperty("slices").EnumerateArray()
                .Select(slice => Assert.Single(slice.GetProperty("figures").EnumerateArray()).GetProperty("value").GetDecimal()));
        Assert.Equal(2, (await Admin.ReportAsync("R01", $"&facilityId={far}")).Value);
        Assert.Equal(["Near"], (await reader.ReportAsync("R01")).Titles);
        Assert.Equal(1, (await reader.ReportAsync("R03")).Value);
        Assert.Equal(Forbidden, Of(await reader.GetAsync($"{PathOf("R01")}?facilityId={far}")));
    }

    [Fact]
    public async Task ALostRightClosesTheReportAtOnce()
    {
        await AddWorkAsync(Organization.FacilityId);
        var reader = await AddPersonAsync("planner", Role.Planner);
        Assert.Equal(1, (await reader.ReportAsync("R01")).Value);

        await ChangeRoleAsync("planner", Role.Technician);

        Assert.Equal(Forbidden, Of(await reader.GetAsync(PathOf("R01"))));
        Assert.Equal(Forbidden, Of(await reader.GetAsync($"{PathOf("R01")}/export?format=Csv")));
        Assert.Equal(Forbidden, Of(await reader.GetAsync(ReportReader.Catalogue)));
    }

    [Fact]
    public async Task AReportNeedsTheRightOfItsRecordsToo()
    {
        var planner = await AddPersonAsync("planner", Role.Planner);

        var orders = Assert.Single(await ListAsync(planner), row => TextOf(row, "id") == "R39");

        Assert.Equal("NoRight", TextOf(orders, "obstacle"));
        Assert.Equal(Forbidden, Of(await planner.GetAsync(PathOf("R39"))));
    }

    [Fact]
    public async Task ARangeThatMakesNoSenseIsRefused()
    {
        var turned = await Admin.GetAsync($"{PathOf("R01")}?from=2026-05-05&to=2026-05-04");
        var tooLong = await Admin.GetAsync($"{PathOf("R10")}?from=2026-01-01&to=2026-02-12");
        var present = await Admin.GetAsync($"{PathOf("R03")}?from=2026-05-04&to=2026-05-05");
        var team = await Admin.GetAsync($"{PathOf("R34")}?teamId={Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.BadRequest, turned.Status);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "report.range"), Of(tooLong));
        Assert.Equal(["from", "to"], present.Fields.Order());
        Assert.Equal(["teamId"], team.Fields);
    }

    private static string PathOf(string id) => $"{ReportReader.Catalogue}/{id}";

    private static string? TextOf(JsonElement row, string name) => row.GetProperty(name).GetString();

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(OrganizationClient person) =>
        [.. (await person.ReadAsync(ReportReader.Catalogue)).EnumerateArray()];
}
