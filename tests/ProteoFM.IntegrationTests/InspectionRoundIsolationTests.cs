using Npgsql;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class InspectionRoundIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.inspection_programs SET facility_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.inspection_programs")]
    [InlineData("UPDATE org.inspection_program_checkpoints SET position = 2")]
    [InlineData("UPDATE org.inspection_rounds SET due_at = now()")]
    [InlineData("DELETE FROM org.inspection_rounds")]
    [InlineData("UPDATE org.inspection_round_checkpoints SET procedure_version_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.inspection_round_checkpoints")]
    public async Task TheApiCannotRewriteARound(string sql) =>
        await AssertRefusedAsync(database.ApiConnection, sql);

    [Theory]
    [InlineData("UPDATE org.inspection_programs SET name = 'X'")]
    [InlineData("DELETE FROM org.inspection_program_checkpoints")]
    [InlineData("UPDATE org.inspection_rounds SET started_at = now()")]
    [InlineData("UPDATE org.inspection_round_checkpoints SET outcome = 'LeftOut'")]
    public async Task TheWorkerOnlyMakesRounds(string sql) =>
        await AssertRefusedAsync(database.WorkerConnection, sql);

    [Theory]
    [InlineData("UPDATE org.inspection_rounds SET started_at = starts_at",
        "UPDATE org.inspection_rounds SET started_at = starts_at, finished_at = starts_at, is_nonconforming = false")]
    [InlineData("UPDATE org.inspection_round_checkpoints SET outcome_reason = outcome_reason",
        "UPDATE org.inspection_round_checkpoints SET outcome = 'LeftOut', outcome_reason = 'X', "
        + "outcome_by = gen_random_uuid(), outcome_at = now()")]
    public async Task WhatIsSettledStays(string change, string settle)
    {
        Assert.Equal(1, await RunAsync(database.ApiConnection, change));
        Assert.Equal(1, await RunAsync(database.ApiConnection, settle));

        Assert.Equal(0, await RunAsync(database.ApiConnection, change));
    }

    [Fact]
    public async Task ANewRoundIsNeverFinished()
    {
        const string Copy =
            "INSERT INTO org.inspection_rounds (tenant_id, id, program_id, facility_id, period_on, starts_at, due_at, started_at, "
            + "finished_at, is_nonconforming, created_at) SELECT tenant_id, gen_random_uuid(), program_id, facility_id, "
            + "period_on + 1, starts_at, due_at, starts_at, starts_at, false, now() FROM org.inspection_rounds";

        await AssertRefusedAsync(database.ApiConnection, Copy);
        await AssertRefusedAsync(database.WorkerConnection, Copy);
    }

    [Fact]
    public async Task ACheckpointNamesOnlyRecordsOfItsOwnOrganization()
    {
        const string Copy =
            "INSERT INTO org.inspection_round_checkpoints (tenant_id, id, round_id, position, facility_id, location_id, "
            + "procedure_version_id, assignee_id) SELECT tenant_id, gen_random_uuid(), round_id, 2, facility_id, location_id, "
            + "$1, assignee_id FROM org.inspection_round_checkpoints";
        const string Find = "SELECT id FROM org.procedure_versions WHERE tenant_id = $1";

        var crossing = await Assert.ThrowsAsync<PostgresException>(
            async () => await RunAsync(database.WorkerConnection, Copy, (await other.ExecuteAsync(Find, other.Id))!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossing.SqlState);
        Assert.Equal(1, await RunAsync(database.WorkerConnection, Copy, (await own.ExecuteAsync(Find, own.Id))!));
    }

    [Fact]
    public async Task APeriodHasOneRound()
    {
        var twice = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection,
            "INSERT INTO org.inspection_rounds (tenant_id, id, program_id, facility_id, period_on, starts_at, due_at, created_at) "
            + "SELECT tenant_id, gen_random_uuid(), program_id, facility_id, period_on, starts_at, due_at, now() "
            + "FROM org.inspection_rounds"));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, twice.SqlState);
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
