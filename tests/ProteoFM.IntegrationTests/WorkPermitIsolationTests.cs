using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class WorkPermitIsolationTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Copy =
        "INSERT INTO org.work_permits (tenant_id, id, work_order_id, permit_type_id, type_version_id, state, "
        + "scope_work_type_id, valid_from, valid_until, applicant_id, decided_by, created_at, version) "
        + "SELECT tenant_id, gen_random_uuid(), work_order_id, permit_type_id, type_version_id, 'Draft', "
        + "scope_work_type_id, valid_from, valid_until, applicant_id, NULL::uuid, now(), 1 FROM org.work_permits";

    private TestOrganization own = null!;
    private TestOrganization other = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        own = await TestOrganization.CreateAsync(database);
        other = await TestOrganization.CreateAsync(database);
        await IsolationSeed.FillAsync(own);
        await IsolationSeed.FillAsync(other);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("DELETE FROM org.work_permits")]
    [InlineData("UPDATE org.work_permits SET applicant_id = gen_random_uuid()")]
    [InlineData("UPDATE org.work_permits SET work_order_id = gen_random_uuid()")]
    [InlineData("UPDATE org.work_permits SET permit_type_id = gen_random_uuid()")]
    [InlineData("UPDATE org.work_permits SET created_at = now()")]
    [InlineData("UPDATE org.work_permit_type_versions SET terms = '{}'")]
    [InlineData("DELETE FROM org.work_permit_type_versions")]
    [InlineData("UPDATE org.work_permit_types SET key = 'hot_work'")]
    [InlineData("DELETE FROM org.work_permit_types")]
    [InlineData("UPDATE org.work_permit_requirements SET permit_type_id = gen_random_uuid()")]
    [InlineData("UPDATE org.work_permit_crew SET membership_id = gen_random_uuid()")]
    public async Task TheApiCannotRewriteWhatWasPermitted(string sql) =>
        await AssertRefusedAsync(database.ApiConnection, sql);

    [Theory]
    [InlineData("UPDATE org.work_permits SET valid_until = now()")]
    [InlineData("UPDATE org.work_permits SET decided_by = gen_random_uuid()")]
    [InlineData("DELETE FROM org.work_permits")]
    [InlineData("DELETE FROM org.work_permit_requirements")]
    [InlineData("DELETE FROM org.work_permit_crew")]
    [InlineData("SELECT * FROM org.work_permit_types")]
    public async Task TheWorkerReadsAndWritesOnlyWhatItNeeds(string sql) =>
        await AssertRefusedAsync(database.WorkerConnection, sql);

    [Fact]
    public async Task APermitBeginsAsADraft()
    {
        await AssertRefusedAsync(
            database.ApiConnection, Copy.Replace("NULL::uuid", "decided_by", StringComparison.Ordinal));
        await AssertRefusedAsync(
            database.ApiConnection, Copy.Replace("'Draft'", "'Submitted'", StringComparison.Ordinal));

        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy));
    }

    /// <summary>The rule of the services once more, for somebody who writes past them.</summary>
    [Theory]
    [InlineData("UPDATE org.work_permits SET decided_by = applicant_id")]
    [InlineData("UPDATE org.work_permits SET reviewed_by = applicant_id")]
    [InlineData("UPDATE org.work_permits SET decided_by = NULL")]
    [InlineData("UPDATE org.work_permits SET started_at = NULL")]
    [InlineData("UPDATE org.work_permits SET valid_until = valid_from")]
    [InlineData("UPDATE org.work_permits SET closed_by = applicant_id")]
    [InlineData("UPDATE org.work_permits SET handed_back_by = decided_by, closed_by = decided_by")]
    [InlineData("UPDATE org.work_permit_requirements SET lifted_at = now()")]
    public async Task TheDatabaseKeepsTheRulesOfAPermit(string sql) =>
        await AssertStateAsync(PostgresErrorCodes.CheckViolation, sql);

    [Fact]
    public async Task WorkHasOneStartedPermitOfAType()
    {
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy));

        await AssertStateAsync(
            PostgresErrorCodes.UniqueViolation,
            "UPDATE org.work_permits SET decided_by = gen_random_uuid(), started_at = now(), state = 'Active'");
    }

    /// <summary>A need of one work order is lifted by somebody. It does not vanish.</summary>
    [Fact]
    public async Task TheNeedOfAWorkOrderIsNotDeleted()
    {
        Assert.Equal(0, await RunAsync(database.ApiConnection, "DELETE FROM org.work_permit_requirements"));
        Assert.Equal(1, await RunAsync(
            database.ApiConnection,
            "UPDATE org.work_permit_requirements SET lifted_at = now(), lifted_by = created_by, lift_reason = 'No fire.'"));
    }

    [Fact]
    public async Task ACrewNamesOnlyMembersOfItsOwnOrganization()
    {
        var foreign = await other.ExecuteAsync("SELECT id FROM identity.memberships WHERE tenant_id = $1", other.Id);

        await AssertStateAsync(
            PostgresErrorCodes.ForeignKeyViolation,
            "INSERT INTO org.work_permit_crew (tenant_id, permit_id, membership_id) "
            + "SELECT tenant_id, id, $1 FROM org.work_permits",
            foreign!);
    }

    private Task AssertRefusedAsync(string connection, string sql) =>
        ExpectAsync(connection, PostgresErrorCodes.InsufficientPrivilege, sql, []);

    private Task AssertStateAsync(string state, string sql, params object[] values) =>
        ExpectAsync(database.ApiConnection, state, sql, values);

    private async Task ExpectAsync(string connection, string state, string sql, object[] values)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(connection, sql, values));

        Assert.Equal(state, refusal.SqlState);
    }

    private async Task<int> RunAsync(string role, string sql, params object[] values)
    {
        await using var connection = await DatabaseFixture.OpenAsync(role);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        tenant.Parameters.AddWithValue(own.Id.ToString());
        await tenant.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        var changed = await command.ExecuteNonQueryAsync(Token);
        await transaction.CommitAsync(Token);
        return changed;
    }
}
