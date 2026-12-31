using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class SecurityIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.patrol_programs SET facility_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.patrol_programs")]
    [InlineData("UPDATE org.patrol_rounds SET shift = 'X'")]
    [InlineData("DELETE FROM org.patrol_rounds")]
    [InlineData("UPDATE org.patrol_visits SET visited_at = now()")]
    [InlineData("DELETE FROM org.patrol_visits")]
    [InlineData("UPDATE org.patrol_misses SET reason = 'LeftOut'")]
    [InlineData("DELETE FROM org.patrol_misses")]
    [InlineData("UPDATE org.security_incidents SET title = 'X'")]
    [InlineData("UPDATE org.security_incidents SET description = 'X'")]
    [InlineData("UPDATE org.security_incidents SET severity = 'Low'")]
    [InlineData("DELETE FROM org.security_incidents")]
    [InlineData("UPDATE org.security_incident_entries SET text = 'X'")]
    [InlineData("DELETE FROM org.security_incident_entries")]
    [InlineData("UPDATE org.security_incident_files SET file_id = NULL")]
    [InlineData("DELETE FROM org.security_incident_files")]
    [InlineData("UPDATE org.security_incident_notices SET recipients = 0")]
    [InlineData("DELETE FROM org.security_incident_notices")]
    [InlineData("UPDATE org.security_handovers SET to_user_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.security_handovers")]
    [InlineData("UPDATE org.security_handover_incidents SET incident_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.security_handover_incidents")]
    [InlineData("UPDATE org.security_visitors SET name = 'X'")]
    [InlineData("UPDATE org.security_visitors SET clear_at = now()")]
    public async Task TheApiCannotRewriteWhatHappened(string sql) => await AssertRefusedAsync(database.ApiConnection, sql);

    [Theory]
    [InlineData("SELECT * FROM org.security_incident_entries")]
    [InlineData("SELECT created_by FROM org.security_incident_files")]
    [InlineData("SELECT * FROM org.security_handovers")]
    [InlineData("SELECT * FROM org.security_handover_incidents")]
    [InlineData("UPDATE org.security_incidents SET state = 'Closed'")]
    [InlineData("UPDATE org.security_visitors SET name = 'X'")]
    [InlineData("UPDATE org.patrol_misses SET reason = 'LeftOut'")]
    public async Task TheWorkerReadsAndWritesOnlyWhatItNeeds(string sql) =>
        await AssertRefusedAsync(database.WorkerConnection, sql);

    /// <summary>The last guard when two sweeps come at the same moment.</summary>
    [Theory]
    [InlineData(
        "INSERT INTO org.patrol_misses (tenant_id, checkpoint_id, facility_id, reason, raised_at) "
        + "SELECT tenant_id, checkpoint_id, facility_id, reason, now() FROM org.patrol_misses")]
    [InlineData(
        "INSERT INTO org.security_incident_notices (tenant_id, incident_id, level, recipients, sent_at) "
        + "SELECT tenant_id, incident_id, level, 1, now() FROM org.security_incident_notices")]
    public async Task NothingIsRaisedTwice(string sql)
    {
        var twice = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection, sql));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, twice.SqlState);
    }

    [Fact]
    public async Task ASiteHasOneWaitingHandover()
    {
        const string Copy =
            "INSERT INTO org.security_handovers (tenant_id, id, facility_id, shift, from_user_id, to_user_id, created_at) "
            + "SELECT tenant_id, gen_random_uuid(), facility_id, shift, from_user_id, to_user_id, now() "
            + "FROM org.security_handovers";

        var twice = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, Copy));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, twice.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, "UPDATE org.security_handovers SET withdrawn_at = now()"));
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy));
    }

    [Fact]
    public async Task AnIncidentBeginsOpen()
    {
        const string Copy =
            "INSERT INTO org.security_incidents (tenant_id, id, facility_id, severity, state, title, description, occurred_at, "
            + "reported_by, reported_at, holder_id, resolved_at, version) SELECT tenant_id, gen_random_uuid(), facility_id, "
            + "severity, 'Resolved', title, description, occurred_at, reported_by, reported_at, holder_id, now(), 1 "
            + "FROM org.security_incidents";

        await AssertRefusedAsync(database.ApiConnection, Copy);
    }

    [Fact]
    public async Task AHandoverNamesOnlyIncidentsOfItsOwnOrganization()
    {
        const string Add =
            "INSERT INTO org.security_handover_incidents (tenant_id, handover_id, incident_id, facility_id) "
            + "SELECT tenant_id, id, $1, facility_id FROM org.security_handovers";
        var foreign = await other.ExecuteAsync("SELECT id FROM org.security_incidents WHERE tenant_id = $1", other.Id);

        var crossing = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, Add, foreign!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossing.SqlState);
    }

    /// <summary>The seed fills every table, so an empty answer comes from the policy. The last four carry the patrols.</summary>
    [Theory]
    [InlineData("org.patrol_programs")]
    [InlineData("org.patrol_rounds")]
    [InlineData("org.patrol_visits")]
    [InlineData("org.patrol_misses")]
    [InlineData("org.security_incidents")]
    [InlineData("org.security_incident_entries")]
    [InlineData("org.security_incident_files")]
    [InlineData("org.security_incident_notices")]
    [InlineData("org.security_handovers")]
    [InlineData("org.security_handover_incidents")]
    [InlineData("org.security_visitors")]
    [InlineData("org.inspection_programs")]
    [InlineData("org.inspection_program_checkpoints")]
    [InlineData("org.inspection_rounds")]
    [InlineData("org.inspection_round_checkpoints")]
    public async Task APersonOfAVendorReadsNoRow(string table)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);

        Assert.NotEqual(0L, await CountAsync(connection, table, vendor: null));
        Assert.Equal(0L, await CountAsync(connection, table, Guid.NewGuid()));
    }

    private async Task<long> CountAsync(NpgsqlConnection connection, string table, Guid? vendor)
    {
        await using var person = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.vendor_id', $2, true)", connection);
        person.Parameters.AddWithValue($"{own.Id}");
        person.Parameters.AddWithValue($"{vendor}");
        await person.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
        return (long)(await command.ExecuteScalarAsync(Token))!;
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
