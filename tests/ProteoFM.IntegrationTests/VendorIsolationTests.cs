using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Two vendors at the same site know nothing of each other, in the portal and in the database itself.</summary>
public sealed class VendorIsolationTests(DatabaseFixture database, StorageFixture storage)
    : VendorTestBase(database, storage), IClassFixture<StorageFixture>
{
    /// <summary>Card S2-E: A and B cannot see the records of each other at the same facility.</summary>
    [Fact]
    public async Task TwoVendorsAtOneSiteDoNotSeeEachOther()
    {
        var (a, b) = (await HireAsync("Alpha"), await HireAsync("Beta"));
        await SucceedAsync(StepAsync(a.Client, a.Job, "Accept"));
        var file = await SucceedAsync(UploadAsync(a.Client, $"{PortalJobs}/{a.Job}/files"), HttpStatusCode.Created);
        await Organization.PassFilesAsync();

        Assert.Equal([a.Job], await JobsOfAsync(a.Client));
        Assert.Equal([b.Job], await JobsOfAsync(b.Client));
        Assert.Equal(NotFound, (await b.Client.GetAsync($"{PortalJobs}/{a.Job}")).Refusal);
        Assert.Equal(NotFound, (await b.Client.PostAsync(
            $"{PortalJobs}/{a.Job}/updates", new { step = "Submit", version = 2 })).Refusal);
        Assert.Equal(NotFound, (await b.Client.GetAsync($"{PortalJobs}/{a.Job}/files/{file.Id}/content")).Refusal);
        // Also not through the own job.
        Assert.Equal(NotFound, (await b.Client.GetAsync($"{PortalJobs}/{b.Job}/files/{file.Id}/content")).Refusal);
        Assert.Equal(NotFound, (await UploadAsync(b.Client, $"{PortalJobs}/{a.Job}/files")).Refusal);
    }

    /// <summary>
    /// The policies of the database hold also for a query that forgets the vendor. The queries here name no vendor.
    /// </summary>
    [Fact]
    public async Task TheDatabaseKeepsTheVendorsApartWithoutTheQueries()
    {
        var (a, b) = (await HireAsync("Alpha"), await HireAsync("Beta"));
        await AddDocumentAsync(a.Vendor);
        await FinishAsync(b);
        await SucceedAsync(Admin.PostAsync($"vendor-jobs/{b.Job}/rating", new { score = 2, comment = "Late." }));
        await SucceedAsync(Admin.PostAsync($"vendor-jobs/{a.Job}/service-notes", new { text = "They called." }));
        await UploadAsync(Admin, $"work-orders/{a.Work}/files");
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await EnterAsync(connection, a.Vendor);

        Assert.Equal([a.Vendor], await IdsAsync(connection, "SELECT id FROM org.vendors"));
        Assert.Equal([a.Job], await IdsAsync(connection, "SELECT id FROM org.vendor_jobs"));
        Assert.Equal([a.Contract], await IdsAsync(connection, "SELECT id FROM org.vendor_contracts"));
        Assert.Equal([a.Access], await IdsAsync(connection, "SELECT id FROM org.vendor_accesses"));
        Assert.Equal([a.Job], await IdsAsync(connection, "SELECT job_id FROM org.vendor_access_jobs"));
        Assert.Equal([a.Work], await IdsAsync(connection, "SELECT id FROM org.work_orders"));
        // What the organization keeps for itself is hidden from the vendor that it is about, too.
        foreach (var query in new[]
        {
            "SELECT id FROM org.vendor_updates", "SELECT id FROM org.vendor_documents", "SELECT id FROM org.vendor_ratings",
            "SELECT facility_id FROM org.vendor_sites", "SELECT id FROM org.files",
        })
        {
            Assert.Empty(await IdsAsync(connection, query));
        }

        // A write for the other vendor is refused as well.
        await using var write = new NpgsqlCommand("UPDATE org.vendor_jobs SET version = version + 1 WHERE id = $1", connection)
        {
            Parameters = { new() { Value = b.Job } },
        };
        Assert.Equal(0, await write.ExecuteNonQueryAsync(Token));
    }

    /// <summary>A person of a vendor never gets a role, a team or a department, whoever writes it.</summary>
    [Fact]
    public async Task APersonOfAVendorNeverGetsARole()
    {
        var hired = await HireAsync("Alpha");
        var member = (Guid)(await Organization.ExecuteAsync(
            "SELECT membership_id FROM org.vendor_accesses WHERE id = $1", hired.Access))!;

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => Organization.GrantAsync(member, Organization.FacilityId, Role.Technician));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        var search = $"members?search={Uri.EscapeDataString(hired.Email)}";
        Assert.Empty(ItemsOf(await Admin.ReadAsync(search)));
        var team = await CreateTeamAsync();
        var joined = await Admin.PutAsync(
            $"teams/{team}/members", new { version = await VersionOfAsync("teams", team), memberIds = new[] { member } });
        Assert.Equal(HttpStatusCode.BadRequest, joined.Status);
        Assert.Contains("memberIds", joined.Fields);
    }

    [Fact]
    public async Task AnAssetOfAVendorStandsAtOneOfItsSites()
    {
        var elsewhere = await Admin.AddFacilityAsync("SOUTH");
        var asset = await AddAssetAsync("S-1", elsewhere);

        var refused = await Admin.PostAsync("vendors", VendorOf("Alpha", new { assetIds = new[] { asset } }));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("assetIds", refused.Fields);
        var vendor = await AddVendorAsync("Beta");
        // Around the service, the database says it itself.
        var failure = await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(
            "INSERT INTO org.vendor_assets (tenant_id, vendor_id, asset_id) VALUES ($1, $2, $3)",
            Organization.Id, vendor, asset));
        Assert.Equal("tr_vendor_assets_site", failure.ConstraintName);
    }

    private async Task AddDocumentAsync(Guid vendor) => await SucceedAsync(
        Admin.PostAsync($"vendors/{vendor}/documents", new { kind = "Insurance", name = "Liability", noticeDays = 30 }),
        HttpStatusCode.Created);

    private async Task EnterAsync(NpgsqlConnection connection, Guid vendor)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.vendor_id', $2, true)", connection)
        {
            Parameters = { new() { Value = $"{Organization.Id}" }, new() { Value = $"{vendor}" } },
        };
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<IReadOnlyList<Guid>> IdsAsync(NpgsqlConnection connection, string query)
    {
        await using var command = new NpgsqlCommand(query, connection);
        await using var reader = await command.ExecuteReaderAsync(Token);
        List<Guid> ids = [];
        while (await reader.ReadAsync(Token))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }
}
