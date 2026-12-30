using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the role of the API, past every rule of the application.</summary>
public sealed class LocationSharingIsolationTests(DatabaseFixture database) : LocationSharingTestBase(database)
{
    private static readonly string[] Tables = ["sharing_policies", "sharing_sessions", "sharing_points", "sharing_looks"];

    private Person ada = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await PublishAsync();
        ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        await Admin.ReadAsync($"dispatch/live?facilityId={Organization.FacilityId}");
    }

    [Fact]
    public async Task AnotherOrganizationAndAVendorSeeNothing()
    {
        var other = await TestOrganization.CreateAsync(Database);

        foreach (var table in Tables)
        {
            var sql = $"SELECT count(*) FROM org.{table}";
            Assert.Equal(1L, await ReadAsync(Organization.Id, sql));
            Assert.Equal(0L, await ReadAsync(other.Id, sql));
            Assert.Equal(0L, await ReadAsync(Organization.Id, sql, Guid.CreateVersion7()));
        }
    }

    [Theory]
    [InlineData("UPDATE org.sharing_policies SET retention_hours = 720")]
    [InlineData("DELETE FROM org.sharing_policies")]
    [InlineData("UPDATE org.sharing_sessions SET started_at = now()")]
    [InlineData("UPDATE org.sharing_points SET latitude = 0")]
    [InlineData("UPDATE org.sharing_points SET measured_at = now()")]
    [InlineData("UPDATE org.sharing_looks SET viewer_id = gen_random_uuid()")]
    public async Task TheApplicationCannotRewriteARecord(string sql)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReadAsync(Organization.Id, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task ASessionThatIsOverNeverOpensAgain()
    {
        await TellAsync(ada.Client, "stop");

        Assert.Null(await ReadAsync(
            Organization.Id,
            "UPDATE org.sharing_sessions SET ended_at = NULL, end_reason = NULL, keep_until = NULL RETURNING id"));
    }

    private async Task<object?> ReadAsync(Guid organization, string sql, Guid? vendor = null)
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var choose = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.vendor_id', $2, true)", connection)
        {
            Parameters = { new() { Value = $"{organization}" }, new() { Value = $"{vendor}" } },
        })
        {
            await choose.ExecuteNonQueryAsync(Token);
        }

        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Token);
    }
}
