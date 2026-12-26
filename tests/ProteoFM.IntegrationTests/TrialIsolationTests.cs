using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API does, so that a mistake in the application alone removes nothing.</summary>
public sealed class TrialIsolationTests(DatabaseFixture database) : TrialTestBase(database)
{
    public static TheoryData<string> MarkedTables =>
        ["org.facilities", "org.locations", "org.asset_categories", "org.assets", "org.work_orders"];

    [Fact]
    public async Task TheDatabaseDeletesSamplesOnly()
    {
        var real = await CreateWorkAsync();
        await AddSamplesAsync();
        const string Delete = "DELETE FROM org.work_orders WHERE tenant_id = $1 AND (sample_set_id IS NULL) = $2";
        await Organization.ExecuteAsync(
            """
            INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at)
            VALUES ($1, gen_random_uuid(), $2, gen_random_uuid(), 'Timer', now())
            """,
            Organization.Id, real);

        Assert.Equal(0, await RunAsync(Organization.Id, "DELETE FROM org.time_entries WHERE tenant_id = $1"));
        Assert.Equal(0, await RunAsync(Organization.Id, Delete, true));
        Assert.Equal(5, await RunAsync(
            Organization.Id,
            """
            WITH periods AS (DELETE FROM org.sla_periods WHERE tenant_id = $1)
            DELETE FROM org.work_orders WHERE tenant_id = $1 AND (sample_set_id IS NULL) = $2
            """,
            false));
    }

    /// <summary>Nothing refers to the real record, so only the policy keeps it. The owner of the database could delete it.</summary>
    [Theory]
    [MemberData(nameof(MarkedTables))]
    public async Task ARealRecordThatNothingRefersToStays(string table)
    {
        await AddSamplesAsync();
        var real = table switch
        {
            "org.facilities" => await Admin.AddFacilityAsync("NEW"),
            "org.locations" => await AddAsync(
                "locations", new { kind = "Building", parentId = Organization.FacilityId, code = "NEW", name = "New" }),
            "org.asset_categories" => await AddCategoryAsync(),
            "org.assets" => await AddAsync("assets", new
            {
                code = "NEW",
                name = "New",
                categoryId = await AddCategoryAsync(),
                facilityId = Organization.FacilityId,
                criticality = "Low",
            }),
            _ => await CreateWorkAsync(),
        };
        var delete = $"DELETE FROM {table} WHERE tenant_id = $1 AND id = $2";

        Assert.Equal(0, await RunAsync(Organization.Id, delete, real));

        await Organization.ExecuteAsync(delete, Organization.Id, real);
        Assert.Equal(0, await CountAsync(table, $"id = '{real}'"));
    }

    [Theory]
    [MemberData(nameof(MarkedTables))]
    public async Task NoRightTurnsARealRecordIntoASample(string table)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            Organization.Id, $"UPDATE {table} SET sample_set_id = gen_random_uuid() WHERE tenant_id = $1"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task ATrialAndItsSamplesStayInTheirOrganization()
    {
        await AddSamplesAsync();
        var other = await TestOrganization.CreateAsync(Database);
        const string Start =
            "INSERT INTO identity.trial_periods (tenant_id, id, started_at, ends_at, started_by) "
            + "VALUES ($1, gen_random_uuid(), now(), '2099-01-01', gen_random_uuid())";

        // The first value is the organization that is asked for, and another one is chosen.
        var error = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(other.Id, Start));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        Assert.Equal(0, await RunAsync(other.Id, "DELETE FROM org.work_orders WHERE tenant_id = $1"));
        Assert.Equal(0, await RunAsync(other.Id, "DELETE FROM identity.sample_sets WHERE tenant_id = $1"));

        var client = new OrganizationClient(await Api.SignInAsync(other), other);
        var entitlement = await client.ReadAsync("entitlement");
        Assert.Equal("Available", TextOf(entitlement, "state"));
        Assert.Equal(0, (await client.DeleteAsync("samples")).Body.GetProperty("removed").GetInt32());
        Assert.Equal(5, await CountAsync("org.work_orders"));
    }

    private Task<Guid> AddCategoryAsync() => AddAsync("asset-categories", new { code = "NEW", name = "New" });

    private async Task<Guid> AddAsync(string path, object body)
    {
        var added = await Admin.PostAsync(path, body);
        Assert.Equal(HttpStatusCode.Created, added.Status);
        return added.Id;
    }

    /// <summary>Runs one statement about this organization while <paramref name="chosen"/> is chosen, and undoes it.</summary>
    private async Task<int> RunAsync(Guid chosen, string sql, params object[] values)
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var choose = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        choose.Parameters.AddWithValue(chosen.ToString());
        await choose.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(Organization.Id);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteNonQueryAsync(Token);
    }
}
