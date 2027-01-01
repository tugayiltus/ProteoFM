using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class ReliabilityIsolationTests(DatabaseFixture database) : IAsyncLifetime
{
    private TestOrganization own = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await IsolationSeed.FillAsync(own);
        await IsolationSeed.FillAsync(other);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("DELETE FROM org.asset_risks")]
    [InlineData("UPDATE org.asset_risks SET asset_id = gen_random_uuid()")]
    [InlineData("UPDATE org.asset_risks SET observed_at = now()")]
    [InlineData("DELETE FROM org.interval_proposals")]
    [InlineData("UPDATE org.interval_proposals SET proposed_every = 1")]
    [InlineData("UPDATE org.interval_proposals SET plan_version = 9")]
    [InlineData("DELETE FROM org.failure_analyses")]
    [InlineData("UPDATE org.failure_analyses SET asset_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.failure_analysis_changes")]
    [InlineData("UPDATE org.failure_analysis_changes SET reason = 'X'")]
    [InlineData("DELETE FROM org.production_records")]
    [InlineData("UPDATE org.production_records SET good = 1")]
    [InlineData("DELETE FROM org.condition_pilots")]
    [InlineData("UPDATE org.condition_pilots SET result = '{}'")]
    [InlineData("DELETE FROM org.channel_outages")]
    [InlineData("UPDATE org.channel_outages SET last_sample_at = now()")]
    [InlineData("UPDATE org.channels SET installed_at = now()")]
    public async Task NoRoleOfTheApplicationHasTheRight(string sql)
    {
        foreach (var role in new[] { database.ApiConnection, database.WorkerConnection })
        {
            await AssertRefusedAsync(role, sql);
        }
    }

    [Fact]
    public async Task OnlyTheWorkerFindsRisksAndItDecidesNothing()
    {
        await AssertRefusedAsync(database.ApiConnection, "UPDATE org.asset_risks SET confidence = 'High'");
        await AssertRefusedAsync(database.ApiConnection, "UPDATE org.asset_risk_checks SET checked_at = now()");
        await AssertRefusedAsync(database.WorkerConnection, "UPDATE org.interval_proposals SET state = 'Accepted'");
        await AssertRefusedAsync(database.WorkerConnection, "SELECT reason FROM org.downtimes");
        await AssertRefusedAsync(database.WorkerConnection, "SELECT produced FROM org.production_records");
        await AssertRefusedAsync(database.WorkerConnection, "SELECT result FROM org.condition_pilots");
        await AssertRefusedAsync(database.WorkerConnection, "UPDATE org.channels SET removed_at = now()");
        await AssertRefusedAsync(database.ApiConnection, "UPDATE org.channel_outages SET ended_at = now()");
        await AssertRefusedAsync(
            database.ApiConnection,
            "INSERT INTO org.channel_outages (tenant_id, id, channel_id, last_sample_at, opened_at) "
            + "SELECT tenant_id, gen_random_uuid(), channel_id, last_sample_at, opened_at FROM org.channel_outages");
    }

    [Theory]
    [InlineData("UPDATE org.asset_risks SET confidence = 'High'", true)]
    [InlineData("UPDATE org.asset_risk_checks SET checked_at = now()", true)]
    [InlineData("UPDATE org.channel_outages SET ended_at = now(), next_sample_at = now()", true)]
    [InlineData(
        "UPDATE org.interval_proposals SET state = 'Rejected', decision_reason = 'R', decided_at = now(), "
        + "decided_by = gen_random_uuid()", false)]
    [InlineData("UPDATE org.failure_analyses SET effect = 'X'", false)]
    [InlineData(
        "UPDATE org.production_records SET withdrawn_at = now(), withdrawn_by = gen_random_uuid(), "
        + "withdrawal_reason = 'R'", false)]
    public async Task AChangeReachesTheOwnOrganizationOnly(string sql, bool isWorker)
    {
        var changed = await RunAsync(isWorker ? database.WorkerConnection : database.ApiConnection, sql);

        var table = sql.Split(' ')[1];
        var ownRows = (long)(await own.ExecuteAsync($"SELECT count(*) FROM {table} WHERE tenant_id = $1", own.Id))!;
        Assert.True(ownRows > 0);
        Assert.Equal(ownRows, changed);
    }

    [Theory]
    [InlineData("UPDATE org.interval_proposals SET state = 'Accepted'")]
    [InlineData("UPDATE org.failure_analyses SET severity = 11")]
    public async Task TheDatabaseKeepsTheRules(string sql)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, sql));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    [Fact]
    public async Task ASensorIsAtOneMachineAtATime()
    {
        const string Copy =
            "INSERT INTO org.channels (tenant_id, id, meter_id, name, quantity, unit, source, source_system, key, "
            + "expected_seconds, is_submeter, is_active, version, created_by, created_at, installed_at) "
            + "SELECT tenant_id, gen_random_uuid(), meter_id, name, quantity, unit, source, source_system, key, "
            + "expected_seconds, is_submeter, true, 1, created_by, now(), now() FROM org.channels WHERE key = 'K'";

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, Copy));

        Assert.Equal(PostgresErrorCodes.ExclusionViolation, refused.SqlState);
        await RunAsync(
            database.ApiConnection,
            "UPDATE org.channels SET is_active = false, removed_at = now() - interval '1 hour', "
            + "removed_by = gen_random_uuid(), removal_reason = 'R' WHERE key = 'K'");
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy));
    }

    private async Task AssertRefusedAsync(string role, string sql)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(role, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    private async Task<int> RunAsync(string role, string sql)
    {
        await using var connection = await DatabaseFixture.OpenAsync(role);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        tenant.Parameters.AddWithValue(own.Id.ToString());
        await tenant.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        var changed = await command.ExecuteNonQueryAsync(Token);
        await transaction.CommitAsync(Token);
        return changed;
    }
}
