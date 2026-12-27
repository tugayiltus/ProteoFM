using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class DowntimeTrialTests(DatabaseFixture database) : TrialTestBase(database)
{
    private static readonly (HttpStatusCode, string) Ended = (HttpStatusCode.Forbidden, "trial.ended");

    /// <summary>The operator chose that people only read after the end.</summary>
    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings) { ["Trial:AtEnd"] = "ReadOnly" };

    [Fact]
    public async Task ATrialThatIsOverReadsAndRecordsNothing()
    {
        await StartAsync();
        var asset = await AddAssetAsync();
        var stop = Stop();
        var recorded = await Admin.PostAsync($"assets/{asset}/downtimes", stop);
        Assert.Equal(HttpStatusCode.Created, recorded.Status);

        var client = await PassTheEndAsync();

        Answer[] answers =
        [
            await client.PostAsync($"assets/{asset}/downtimes", stop),
            await client.PostAsync(
                $"assets/{asset}/downtimes/{recorded.Id}/end",
                new { version = recorded.Version, endedAt = Api.Clock.GetUtcNow() }),
            await client.PutAsync($"assets/{asset}/downtimes/{recorded.Id}", stop),
            await client.PostAsync("failure-modes", new { name = "Bearing" }),
        ];
        Assert.All(answers, answer => Assert.Equal(Ended, answer.Refusal));
        Assert.Single(ItemsOf(await client.ReadAsync($"assets/{asset}/downtimes")));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"assets/{asset}/reliability")).Status);
    }

    [Fact]
    public async Task ASampleAssetHasNoDowntimeAndIsInNoReport()
    {
        await AddSamplesAsync();
        var sample = (Guid)(await Organization.ExecuteAsync(
            "UPDATE org.assets SET criticality = 'Critical' WHERE id = (SELECT id FROM org.assets "
            + "WHERE tenant_id = $1 AND sample_set_id IS NOT NULL LIMIT 1) RETURNING id", Organization.Id))!;

        var refused = await Admin.PostAsync($"assets/{sample}/downtimes", Stop());

        Assert.Equal((HttpStatusCode.Conflict, "sample.not_allowed"), refused.Refusal);
        Assert.Empty(ItemsOf(await Admin.ReadAsync("reports/critical-assets")));
    }

    private object Stop() => new
    {
        isPlanned = false,
        startedAt = Api.Clock.GetUtcNow().AddHours(-1),
        reason = "The bearing is hot.",
        version = 1,
        correctionReason = "The clock was wrong.",
    };

    private async Task<Guid> AddAssetAsync()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }
}
