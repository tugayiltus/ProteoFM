using Npgsql;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class InspectionIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.inspections SET procedure_version_id = gen_random_uuid()")]
    [InlineData("UPDATE org.inspections SET created_by = gen_random_uuid()")]
    [InlineData("DELETE FROM org.inspections")]
    [InlineData("UPDATE org.inspection_answers SET content = NULL")]
    [InlineData("DELETE FROM org.inspection_answers")]
    [InlineData("UPDATE org.inspection_reviews SET reviewed_at = now()")]
    [InlineData("DELETE FROM org.inspection_reviews")]
    [InlineData("UPDATE org.inspection_evidence SET file_id = NULL")]
    [InlineData("DELETE FROM org.inspection_evidence")]
    public async Task TheApiCannotRewriteWhatWasAsked(string sql)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
    }

    [Theory]
    [InlineData("SELECT content FROM org.inspection_answers")]
    [InlineData("SELECT reviewed_by FROM org.inspection_reviews")]
    [InlineData("SELECT heading FROM org.inspections")]
    [InlineData("SELECT declaration FROM org.inspection_evidence")]
    [InlineData("UPDATE org.inspection_evidence SET note = 'X'")]
    public async Task TheWorkerReachesOnlyTheFilesOfTheEvidence(string sql)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
        Assert.Equal(1, await RunAsync(database.WorkerConnection, "UPDATE org.inspection_evidence SET file_id = NULL"));
        Assert.Equal(1L, await other.ExecuteAsync(
            "SELECT count(*) FROM org.inspection_evidence WHERE tenant_id = $1 AND file_id IS NOT NULL", other.Id));
    }

    [Theory]
    [InlineData("UPDATE org.inspections SET version = 2")]
    [InlineData("UPDATE org.inspection_evidence SET note = 'X'")]
    public async Task OnlyOpenRowsOfTheOrganizationChange(string sql)
    {
        Assert.Equal(1, await RunAsync(database.ApiConnection, sql));

        await own.ExecuteAsync(
            "UPDATE org.inspections SET status = 'Cancelled', cancelled_at = now(), cancel_reason = 'X' WHERE tenant_id = $1",
            own.Id);
        Assert.Equal(0, await RunAsync(database.ApiConnection, sql));
    }

    [Fact]
    public async Task AnInspectionNamesOnlyRecordsOfItsOwnOrganization()
    {
        const string Copy =
            "INSERT INTO org.inspections (tenant_id, id, facility_id, procedure_version_id, assignee_id, status, created_by, "
            + "created_at, answers_version, version) SELECT tenant_id, gen_random_uuid(), facility_id, $1, assignee_id, "
            + "'Open', created_by, now(), 0, 1 FROM org.inspections";
        const string Find = "SELECT id FROM org.procedure_versions WHERE tenant_id = $1";

        var crossing = await Assert.ThrowsAsync<PostgresException>(
            async () => await RunAsync(database.ApiConnection, Copy, (await other.ExecuteAsync(Find, other.Id))!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossing.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy, (await own.ExecuteAsync(Find, own.Id))!));
    }

    [Theory]
    [InlineData("'HandedIn', now(), created_by, false, NULL, NULL")]
    [InlineData("'Cancelled', NULL, NULL, NULL, now(), 'X'")]
    public async Task TheApiBeginsOnlyOpenOnes(string state)
    {
        const string Columns = "status, handed_in_at, handed_in_by, is_nonconforming, cancelled_at, cancel_reason";
        string Copy(string values) =>
            $"INSERT INTO org.inspections (tenant_id, id, facility_id, procedure_version_id, assignee_id, started_at, {Columns}, "
            + "created_by, created_at, answers_version, version) SELECT tenant_id, gen_random_uuid(), facility_id, "
            + $"procedure_version_id, assignee_id, now(), {values}, created_by, now(), 0, 1 FROM org.inspections";

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, Copy(state)));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
        Assert.Equal(1, await RunAsync(database.ApiConnection, Copy("'Open', NULL, NULL, NULL, NULL, NULL")));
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
