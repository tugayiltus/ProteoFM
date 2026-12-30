using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about money and what was used up.</summary>
public sealed class ReportCostTests(DatabaseFixture database) : CostTestBase(database)
{
    [Fact]
    public async Task R37IsWhatWorkUsedAndDidNotGiveBack()
    {
        await ReturnAsync(await IssueAsync(await StartWorkAsync(Machine), 3), 1);

        Assert.Equal(2, (await Admin.ReportAsync("R37")).Value);
    }

    [Fact]
    public async Task R42AndR44AddLabourPartsAndThePrice()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work);
        await IssueAsync(work, 1);
        await SucceedAsync(
            Admin.PostAsync($"assets/{Machine}/events", new
            {
                kind = "Purchase",
                occurredOn = "2026-01-05",
                version = (await Admin.GetAsync($"assets/{Machine}")).Version,
                amount = 10_000,
                currency = Lira,
            }), HttpStatusCode.Created);

        var perWork = await Admin.ReportAsync("R42");
        Assert.Equal((1100m, Lira), (perWork.Value!.Value, perWork.Unit));
        Assert.False(perWork.Body.GetProperty("isPartial").GetBoolean());
        Assert.Equal(11_100, (await Admin.ReportAsync("R44", $"&assetId={Machine}")).Value);
    }

    [Fact]
    public async Task R43IsWhatWasSpentAboveTheBudget()
    {
        await SucceedAsync(
            Admin.PostAsync(Budgets, new
            {
                facilityId = Organization.FacilityId,
                departmentId = Department,
                startsOn = Text(Today.AddDays(-20)),
                endsOn = Text(Today.AddDays(20)),
                amount = 1000,
                currency = Lira,
            }), HttpStatusCode.Created);
        await AddCostAsync(1200, new { departmentId = Department });

        Assert.Equal(200, (await Admin.ReportAsync("R43")).Value);
    }
}
