using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Every list and every record says whether it is a sample, and never of which set.</summary>
public sealed class SampleMarkTests(DatabaseFixture database) : TrialTestBase(database)
{
    private Guid category;
    private Guid building;
    private Guid asset;
    private Guid work;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        category = await AddAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        building = await AddAsync(
            "locations", new { kind = "Building", parentId = Organization.FacilityId, code = "H1", name = "Hall" });
        asset = await AddAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category,
            facilityId = Organization.FacilityId,
            locationId = building,
            criticality = "Low",
        });
        work = await AddWorkAsync(Organization.FacilityId, asset);
        await AddSamplesAsync();
    }

    [Theory]
    [InlineData("work-orders?pageSize=100", "id")]
    [InlineData("assets?pageSize=100", "id")]
    [InlineData("assets/lookup?pageSize=100", "id")]
    [InlineData("asset-categories?pageSize=100", "id")]
    [InlineData("locations?pageSize=100", "id")]
    [InlineData("locations/tree", "id")]
    [InlineData("activities?pageSize=100", "subjectId")]
    public async Task AListMarksItsSamplesAndNothingElse(string path, string idName)
    {
        var samples = await SampleIdsAsync();

        var answer = await Admin.ReadAsync(path);

        var rows = answer.ValueKind is JsonValueKind.Array ? [.. answer.EnumerateArray()] : ItemsOf(answer);
        Assert.Contains(rows, IsSample);
        Assert.Contains(rows, row => !IsSample(row));
        Assert.All(rows, row => Assert.Equal(samples.Contains(row.GetProperty(idName).GetGuid()), IsSample(row)));
        AssertNamesNoSet(answer);
    }

    [Fact]
    public async Task ARecordSaysWhetherItIsASample()
    {
        var cases = new (string Path, string Table, Guid Real)[]
        {
            ("work-orders", "org.work_orders", work),
            ("assets", "org.assets", asset),
            ("asset-categories", "org.asset_categories", category),
            ("locations", "org.locations", building),
            ("locations", "org.facilities", Organization.FacilityId),
        };
        foreach (var (path, table, real) in cases)
        {
            var sample = await Admin.ReadAsync($"{path}/{await FirstSampleAsync(table)}");

            Assert.True(IsSample(sample), table);
            Assert.False(IsSample(await Admin.ReadAsync($"{path}/{real}")), table);
            AssertNamesNoSet(sample);
        }
    }

    [Fact]
    public async Task RealWorkAtASampleNamesTheAssetAsTheSample()
    {
        var sample = await FirstSampleAsync("org.assets");
        var mixed = await AddWorkAsync(await FirstSampleAsync("org.facilities"), sample);

        var rows = ItemsOf(await Admin.ReadAsync("work-orders?pageSize=100"));

        foreach (var (id, isAssetSample) in new[] { (work, false), (mixed, true) })
        {
            var row = Assert.Single(rows, item => item.GetProperty("id").GetGuid() == id);
            foreach (var answer in new[] { row, await Admin.ReadAsync($"work-orders/{id}") })
            {
                Assert.False(IsSample(answer));
                Assert.Equal(isAssetSample, IsSample(answer.GetProperty("asset")));
            }
        }
    }

    [Fact]
    public async Task ARequestSaysWhetherItsAssetIsASample()
    {
        var kind = await AddAsync("request-categories", new { name = "Light", priority = "High" });
        var sample = await FirstSampleAsync("org.assets");
        var site = await FirstSampleAsync("org.facilities");

        foreach (var (facilityId, assetId, isSample) in new[]
        {
            (Organization.FacilityId, asset, false),
            (site, sample, true),
        })
        {
            var sent = await Admin.PostAsync(
                "requests",
                new { facilityId, assetId, categoryId = kind, title = "Lamp is dark", description = "At the door." });

            Assert.True(sent.Status == HttpStatusCode.Created, $"{sent.Status} {sent.Body}");
            Assert.Equal(isSample, IsSample(sent.Body.GetProperty("asset")));
            var waiting = Assert.Single(
                ItemsOf(await Admin.ReadAsync("approvals")), row => row.GetProperty("id").GetGuid() == sent.Id);
            Assert.Equal(isSample, IsSample(waiting.GetProperty("asset")));
        }
    }

    private static bool IsSample(JsonElement row) => row.GetProperty("isSample").GetBoolean();

    private static void AssertNamesNoSet(JsonElement answer) =>
        Assert.DoesNotContain("sampleSet", answer.GetRawText(), StringComparison.OrdinalIgnoreCase);

    private async Task<Guid> AddAsync(string path, object body)
    {
        var added = await Admin.PostAsync(path, body);
        Assert.True(added.Status == HttpStatusCode.Created, $"{path}: {added.Status} {added.Body}");
        return added.Id;
    }

    private Task<Guid> AddWorkAsync(Guid facilityId, Guid assetId) => AddAsync("work-orders", new
    {
        facilityId,
        assetId,
        workTypeId = WorkType,
        priority = "Medium",
        title = "Real work",
        description = "Entered by a person.",
    });

    private async Task<Guid> FirstSampleAsync(string table) => (Guid)(await Organization.ExecuteAsync(
        $"SELECT id FROM {table} WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id LIMIT 1",
        Organization.Id))!;

    private async Task<Guid[]> SampleIdsAsync() => (Guid[])(await Organization.ExecuteAsync(
        """
        SELECT array_agg(id) FROM (
            SELECT id FROM org.work_orders WHERE tenant_id = $1 AND sample_set_id IS NOT NULL
            UNION ALL SELECT id FROM org.assets WHERE tenant_id = $1 AND sample_set_id IS NOT NULL
            UNION ALL SELECT id FROM org.asset_categories WHERE tenant_id = $1 AND sample_set_id IS NOT NULL
            UNION ALL SELECT id FROM org.locations WHERE tenant_id = $1 AND sample_set_id IS NOT NULL
            UNION ALL SELECT id FROM org.facilities WHERE tenant_id = $1 AND sample_set_id IS NOT NULL) samples
        """,
        Organization.Id))!;
}
