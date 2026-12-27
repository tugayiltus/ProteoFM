using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class DowntimeIsolationTests(DatabaseFixture database) : IAsyncLifetime
{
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
    [InlineData("DELETE FROM org.downtimes")]
    [InlineData("UPDATE org.downtimes SET asset_id = gen_random_uuid()")]
    [InlineData("UPDATE org.downtimes SET recorded_by = gen_random_uuid()")]
    [InlineData("UPDATE org.downtimes SET recorded_at = now()")]
    [InlineData("UPDATE org.downtime_corrections SET correction_reason = 'X'")]
    [InlineData("DELETE FROM org.downtime_corrections")]
    [InlineData("TRUNCATE org.downtime_corrections")]
    [InlineData("DELETE FROM org.failure_modes")]
    [InlineData("UPDATE org.failure_modes SET created_at = now()")]
    public async Task NoRoleOfTheApplicationHasTheRight(string sql)
    {
        foreach (var role in new[] { database.ApiConnection, database.WorkerConnection })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(role, sql));

            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    [Theory]
    [InlineData("UPDATE org.downtimes SET reason = 'X'")]
    [InlineData("UPDATE org.failure_modes SET name = 'X'")]
    [InlineData("UPDATE org.assets SET operating_status_reason = 'X'")]
    public async Task AChangeReachesTheOwnOrganizationOnly(string sql)
    {
        var changed = await RunAsync(database.ApiConnection, sql);

        var table = sql.Split(' ')[1];
        var ownRows = (long)(await own.ExecuteAsync($"SELECT count(*) FROM {table} WHERE tenant_id = $1", own.Id))!;
        Assert.True(ownRows > 0);
        Assert.Equal(ownRows, changed);
    }

    [Theory]
    [InlineData("asset_id", "org.assets")]
    [InlineData("failure_mode_id", "org.failure_modes")]
    [InlineData("work_order_id", "org.work_orders")]
    public async Task ADowntimeNamesNothingOfAnotherOrganization(string column, string table)
    {
        var foreign = await other.ExecuteAsync($"SELECT id FROM {table} WHERE tenant_id = $1 LIMIT 1", other.Id);
        var asset = column == "asset_id" ? "$1" : "asset_id";
        var link = column == "asset_id" ? string.Empty : $", {column}";

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            database.ApiConnection,
            "INSERT INTO org.downtimes (tenant_id, id, asset_id, is_planned, started_at, ended_at, reason, recorded_by, "
            + $"recorded_at, version{link}) SELECT tenant_id, gen_random_uuid(), {asset}, false, "
            + "now() - interval '2 days', now() - interval '1 day', 'R', gen_random_uuid(), now(), 1"
            + (link.Length == 0 ? string.Empty : ", $1") + " FROM org.downtimes",
            foreign!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
    }

    [Theory]
    [InlineData("UPDATE org.downtimes SET ended_at = started_at", PostgresErrorCodes.CheckViolation)]
    [InlineData("UPDATE org.downtimes SET is_planned = true", PostgresErrorCodes.CheckViolation)]
    [InlineData(
        "INSERT INTO org.downtimes (tenant_id, id, asset_id, is_planned, started_at, reason, recorded_by, recorded_at, "
        + "version) SELECT tenant_id, gen_random_uuid(), asset_id, false, now(), 'R', gen_random_uuid(), now(), 1 "
        + "FROM org.downtimes", PostgresErrorCodes.UniqueViolation)]
    public async Task TheDatabaseKeepsTheRulesOfADowntime(string sql, string violation)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, sql));

        Assert.Equal(violation, refused.SqlState);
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
