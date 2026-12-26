using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class CleaningIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.cleaning_programs SET facility_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.cleaning_programs")]
    [InlineData("UPDATE org.cleaning_rounds SET repeats = NULL")]
    [InlineData("DELETE FROM org.cleaning_rounds")]
    [InlineData("UPDATE org.cleaning_confirmations SET confirmed_at = now()")]
    [InlineData("DELETE FROM org.cleaning_confirmations")]
    [InlineData("UPDATE org.cleaning_checks SET verdict = 'Accepted'")]
    [InlineData("DELETE FROM org.cleaning_checks")]
    [InlineData("UPDATE org.cleaning_follow_ups SET work_order_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.cleaning_follow_ups")]
    public async Task TheApiCannotRewriteWhatHappened(string sql) => await AssertRefusedAsync(database.ApiConnection, sql);

    [Theory]
    [InlineData("UPDATE org.cleaning_programs SET shift = 'X'")]
    [InlineData("UPDATE org.cleaning_rounds SET shift = 'X'")]
    [InlineData("SELECT * FROM org.cleaning_confirmations")]
    [InlineData("SELECT * FROM org.cleaning_checks")]
    [InlineData("SELECT * FROM org.cleaning_follow_ups")]
    [InlineData("SELECT score FROM org.inspections")]
    public async Task TheWorkerReadsAndWritesOnlyWhatItNeeds(string sql) =>
        await AssertRefusedAsync(database.WorkerConnection, sql);

    [Fact]
    public async Task AFollowUpThatEndedStays()
    {
        const string Report = "UPDATE org.cleaning_follow_ups SET reports = reports + 1";
        Assert.Equal(1, await RunAsync(database.ApiConnection, Report));
        Assert.Equal(1, await RunAsync(database.ApiConnection, "UPDATE org.cleaning_follow_ups SET closed_at = reported_at"));

        Assert.Equal(0, await RunAsync(database.ApiConnection, Report));
    }

    /// <summary>The last guard when two requests come at the same moment.</summary>
    [Fact]
    public async Task APlaceHasOneOpenFollowUp()
    {
        const string Copy =
            "INSERT INTO org.cleaning_follow_ups (tenant_id, id, facility_id, program_id, location_id, work_order_id, reports, "
            + "opened_at, reported_at, closed_at) SELECT tenant_id, gen_random_uuid(), facility_id, program_id, location_id, "
            + "gen_random_uuid(), 1, opened_at, reported_at, {0} FROM org.cleaning_follow_ups";

        var twice = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            database.ApiConnection, Copy.Replace("{0}", "NULL", StringComparison.Ordinal)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, twice.SqlState);
        await AssertRefusedAsync(
            database.ApiConnection, Copy.Replace("{0}", "reported_at", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARoundIsRepeatedOnceForEachReason()
    {
        const string Copy =
            """
            WITH added AS (
                INSERT INTO org.inspection_rounds (tenant_id, id, program_id, facility_id, starts_at, due_at, started_at, created_by,
                    created_at)
                SELECT tenant_id, gen_random_uuid(), program_id, facility_id, starts_at, due_at, now(), gen_random_uuid(), now()
                FROM org.inspection_rounds, generate_series(1, $1) RETURNING tenant_id, id, facility_id)
            INSERT INTO org.cleaning_rounds (tenant_id, round_id, facility_id, zone_id, shift, products, equipment, repeats,
                repeats_round_id)
            SELECT added.tenant_id, added.id, added.facility_id, first.zone_id, 'S', '{}', '{}', 'MakeUp', first.round_id
            FROM added, org.cleaning_rounds first
            """;

        var twice = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, Copy, 2));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, twice.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy, 1));
    }

    [Fact]
    public async Task ACleaningRowNamesOnlyRecordsOfItsOwnOrganization()
    {
        const string Move = "UPDATE org.cleaning_programs SET zone_id = $1";
        const string Find = "SELECT location_id FROM org.inspection_program_checkpoints WHERE tenant_id = $1";

        var crossing = await Assert.ThrowsAsync<PostgresException>(
            async () => await RunAsync(database.ApiConnection, Move, (await other.ExecuteAsync(Find, other.Id))!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossing.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, Move, (await own.ExecuteAsync(Find, own.Id))!));
    }

    private async Task AssertRefusedAsync(string connection, string sql)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(connection, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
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
