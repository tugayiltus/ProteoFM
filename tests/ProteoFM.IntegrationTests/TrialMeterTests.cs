using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due meters of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class TrialMeterTests(DatabaseFixture database) : MeterTestBase(database)
{
    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Trial:Enabled"] = "true",
        ["Trial:Days"] = "30",
        ["Trial:AtEnd"] = "ReadOnly",
    };

    [Fact]
    public async Task AfterAReadOnlyEndNobodyWritesAReadingAndNothingIsAskedFor()
    {
        var meter = await AddMeterAsync(nextAt: Now.AddDays(1));
        await RecordAsync(meter, 5);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);

        await GoToAsync(Now.AddDays(Interval + 1));
        await AskForReadingsAsync();

        Assert.Empty(await ReadingWorkAsync(meter));
        Assert.Equal((HttpStatusCode.Forbidden, "trial.ended"), (await ReadingAsync(meter, 6)).Refusal);
        Assert.Single(await HistoryAsync(meter));
    }

    [Fact]
    public async Task ASampleGetsNoMeter()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
        var sample = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.assets WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id LIMIT 1",
            Organization.Id))!;

        var refused = await Planner.PostAsync(
            "meters", new { assetId = sample, unit = Hours, kind = "Counter", terms = ReadingTerms() });

        Assert.Equal((HttpStatusCode.Conflict, "sample.not_allowed"), refused.Refusal);
    }
}
