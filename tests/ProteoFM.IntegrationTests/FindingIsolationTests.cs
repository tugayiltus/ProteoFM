using Npgsql;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class FindingIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.finding_corrections SET root_cause = 'X'")]
    [InlineData("DELETE FROM org.finding_corrections")]
    [InlineData("UPDATE org.finding_verifications SET outcome = 'Passed'")]
    [InlineData("DELETE FROM org.finding_verifications")]
    [InlineData("UPDATE org.findings SET is_critical_question = true")]
    [InlineData("UPDATE org.findings SET created_by = gen_random_uuid()")]
    [InlineData("DELETE FROM org.findings")]
    [InlineData("DELETE FROM org.finding_rules")]
    [InlineData("UPDATE org.work_order_dependencies SET is_required = false")]
    [InlineData("DELETE FROM org.work_order_dependencies")]
    [InlineData("UPDATE org.compliance_documents SET snapshot = '{}'")]
    [InlineData("UPDATE org.compliance_documents SET finding_ids = '{}'")]
    [InlineData("UPDATE org.compliance_documents SET form_ids = '{}'")]
    [InlineData("UPDATE org.compliance_documents SET size = 1, stored_at = now()")]
    [InlineData("DELETE FROM org.compliance_documents")]
    public async Task TheRecordsOfBeforeStay(string sql)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
    }

    [Theory]
    [InlineData("SELECT root_cause FROM org.finding_corrections")]
    [InlineData("SELECT reason FROM org.finding_verifications")]
    [InlineData("SELECT changed_at FROM org.finding_rules")]
    [InlineData("UPDATE org.finding_rules SET automatic_work = 'Never'")]
    [InlineData("SELECT diagnosis FROM org.work_order_dependencies")]
    [InlineData("UPDATE org.findings SET state = 'InCorrection'")]
    public async Task TheWorkerOnlyCountsTheNotices(string sql)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
        Assert.Equal(1, await RunAsync(database.WorkerConnection, "UPDATE org.findings SET notices_sent = 1"));
        Assert.Equal(0, await other.ExecuteAsync("SELECT notices_sent FROM org.findings WHERE tenant_id = $1", other.Id));
    }

    [Theory]
    [InlineData("UPDATE org.compliance_documents SET snapshot = '{}'")]
    [InlineData("UPDATE org.compliance_documents SET finding_ids = '{}'")]
    [InlineData("UPDATE org.compliance_documents SET form_ids = '{}'")]
    [InlineData("UPDATE org.compliance_documents SET requested_at = now()")]
    [InlineData("DELETE FROM org.compliance_documents")]
    public async Task TheWorkerOnlyAddsTheFileToARecord(string sql)
    {
        const string Finish = "UPDATE org.compliance_documents SET size = 1, stored_at = now()";
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
        Assert.Equal(1, await RunAsync(database.WorkerConnection, Finish));
        Assert.IsType<DBNull>(
            await other.ExecuteAsync("SELECT size FROM org.compliance_documents WHERE tenant_id = $1", other.Id));
    }

    [Theory]
    [InlineData("'InCorrection', NULL, NULL")]
    [InlineData("'AwaitingVerification', now(), NULL")]
    [InlineData("'Closed', now(), now()")]
    public async Task TheApiBeginsOnlyOpenOnes(string state)
    {
        static string Copy(string values) =>
            "INSERT INTO org.findings (tenant_id, id, facility_id, is_critical_question, title, severity, responsible_id, "
            + "due_at, due_set_at, notices_sent, created_by, created_at, version, state, corrected_at, closed_at) "
            + "SELECT tenant_id, gen_random_uuid(), facility_id, false, title, severity, responsible_id, due_at, due_set_at, "
            + $"0, created_by, now(), 1, {values} FROM org.findings";

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, Copy(state)));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy("'Open', NULL, NULL")));
    }

    [Fact]
    public async Task TheApiAddsNoRecordThatClaimsToHaveAFile()
    {
        static string Copy(string values) =>
            "INSERT INTO org.compliance_documents (tenant_id, id, inspection_id, number, previous_id, snapshot, "
            + "form_ids, finding_ids, approved_by, approved_at, requested_at, size, stored_at) SELECT tenant_id, gen_random_uuid(), "
            + $"inspection_id, 2, id, snapshot, form_ids, finding_ids, approved_by, now(), now(), {values} FROM org.compliance_documents";

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => RunAsync(database.ApiConnection, Copy("1, now()")));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy("NULL, NULL")));
    }

    [Theory]
    [InlineData("responsible_id", "identity.memberships")]
    [InlineData("inspection_id", "org.inspections")]
    [InlineData("asset_id", "org.assets")]
    public async Task AFindingNamesOnlyRecordsOfItsOwnOrganization(string column, string table)
    {
        // A question belongs to an inspection, and a due time to a responsible person.
        var (names, values) = column switch
        {
            "responsible_id" => ("due_at, due_set_at, notices_sent", "now(), now(), 0"),
            "inspection_id" => ("field_id, notices_sent", "gen_random_uuid(), 0"),
            _ => ("notices_sent", "0"),
        };
        var copy =
            $"INSERT INTO org.findings (tenant_id, id, facility_id, is_critical_question, title, severity, state, {column}, "
            + $"{names}, created_by, created_at, version) SELECT tenant_id, gen_random_uuid(), facility_id, false, 'F', "
            + $"'Low', 'Open', $1, {values}, created_by, now(), 1 FROM org.findings";
        var find = $"SELECT id FROM {table} WHERE tenant_id = $1 LIMIT 1";

        var crossing = await Assert.ThrowsAsync<PostgresException>(
            async () => await RunAsync(database.ApiConnection, copy, (await other.ExecuteAsync(find, other.Id))!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossing.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, copy, (await own.ExecuteAsync(find, own.Id))!));
    }

    /// <summary>Runs a statement for the own organization with the given role.</summary>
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
