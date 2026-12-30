using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about answers and findings.</summary>
public sealed class ReportFindingTests(DatabaseFixture database) : FindingTestBase(database)
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE tenant_id = $1", Organization.Id);
    }

    [Fact]
    public async Task R26CountsRequiredQuestionsWithoutAnAnswer()
    {
        var inspection = await OwnAsync(await TwoQuestionsAsync());
        Assert.Equal(2, (await Admin.ReportAsync("R26")).Value);

        await AnswerAsync(inspection, YesNo(Seal, true), Seal);

        Assert.Equal(1, (await Admin.ReportAsync("R26")).Value);
    }

    [Fact]
    public async Task R27IsTheAverageAgeOfOpenFindings()
    {
        await WrittenAsync("The door sticks.");
        await PassAsync(TimeSpan.FromDays(2));
        await WrittenAsync("The lamp is out.");
        await PassAsync(TimeSpan.FromDays(2));

        Assert.Equal((3m, 6m, 2m), (await Admin.ReportAsync("R27")).Share);
    }

    [Fact]
    public async Task R28IsTheShareOfFindingsThatWereCorrectedInTime()
    {
        var corrected = await WrittenAsync("The door sticks.");
        var forgotten = await WrittenAsync("The lamp is out.");
        await AssignFindingAsync(corrected, Technician.Member);
        await AssignFindingAsync(forgotten, Technician.Member);
        await CorrectAsync(Technician.Client, corrected);
        await VerifyAsync(Planner.Client, corrected);
        Assert.Null((await Admin.ReportAsync("R28")).Value);

        await PassAsync(TimeSpan.FromDays(4));

        Assert.Equal((50m, 1m, 2m), (await Admin.ReportAsync("R28")).Share);
    }

    [Fact]
    public async Task R29CountsAFailureThatCameBackAtTheSameAsset()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var procedure = await TwoQuestionsAsync();
        await FailAsync(procedure, await AddAssetAsync(category.Id, "P-1"), 2);
        await FailAsync(procedure, await AddAssetAsync(category.Id, "P-2"), 1);

        var report = await Admin.ReportAsync("R29");

        Assert.Equal(2, report.Value);
        Assert.Single(report.Rows);
    }

    private async Task FailAsync(Guid procedure, Guid asset, int times)
    {
        for (var time = 0; time < times; time++)
        {
            await HandInAsync((await BeginAsync(
                Technician.Client, Alone(procedure, Technician.Member, asset: asset))).Id);
        }
    }

    private async Task<Guid> AddAssetAsync(Guid categoryId, string code)
    {
        var asset = await Admin.PostAsync(
            "assets", new { facilityId = Organization.FacilityId, categoryId, code, name = "Pump", criticality = "Medium" });
        Assert.True(asset.Status == HttpStatusCode.Created, $"asset: {asset.Status} {asset.Body}");
        return asset.Id;
    }
}
