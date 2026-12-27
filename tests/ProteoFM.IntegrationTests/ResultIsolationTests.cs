using Npgsql;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class ResultIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.result_links SET code_hash = sha256('x')")]
    [InlineData("UPDATE org.result_links SET expires_at = now() + interval '9 years'")]
    [InlineData("UPDATE org.result_links SET inspection_id = gen_random_uuid()")]
    [InlineData("UPDATE org.result_links SET recipient_email = 'x@example.test'")]
    [InlineData("DELETE FROM org.result_links")]
    [InlineData("UPDATE org.result_link_openings SET opened_at = now()")]
    [InlineData("DELETE FROM org.result_link_openings")]
    [InlineData("DELETE FROM org.hold_rules")]
    [InlineData("UPDATE org.quality_holds SET batch = 'X'")]
    [InlineData("DELETE FROM org.quality_holds")]
    [InlineData("UPDATE org.quality_hold_isolations SET place = 'X'")]
    [InlineData("DELETE FROM org.quality_hold_isolations")]
    [InlineData("UPDATE org.quality_hold_decisions SET outcome = 'Released'")]
    [InlineData("DELETE FROM org.quality_hold_decisions")]
    public async Task WhatWasSharedHeldOrDecidedCannotChange(string statement)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, statement));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Theory]
    [InlineData("org.result_links")]
    [InlineData("org.result_link_openings")]
    [InlineData("org.hold_rules")]
    [InlineData("org.quality_holds")]
    [InlineData("org.quality_hold_isolations")]
    [InlineData("org.quality_hold_decisions")]
    public async Task AnOrganizationReadsOnlyItsOwnRowsAndTheWorkerNone(string table)
    {
        var read = $"SELECT count(*) FROM {table}";
        var present = await own.ExecuteAsync($"{read} WHERE tenant_id = $1", own.Id);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection, read));

        Assert.NotEqual(0L, present);
        Assert.Equal(present, await RunAsync(database.ApiConnection, read));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task WithoutAnOrganizationACodeOpensOnlyItsOwnLink()
    {
        const string Read = "SELECT string_agg(tenant_id::text, ',') FROM org.result_links";
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var command = new NpgsqlCommand(Read, connection);
        var closed = await command.ExecuteScalarAsync(Token);
        await using var choose = new NpgsqlCommand(
            "SELECT set_config('app.result_code_hash', encode(sha256($1::text::bytea), 'hex'), true)", connection);
        choose.Parameters.AddWithValue(other.Id.ToString());
        await choose.ExecuteNonQueryAsync(Token);

        Assert.Equal(DBNull.Value, closed);
        Assert.Equal(other.Id.ToString(), await command.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task AWithdrawnLinkStaysWithdrawn()
    {
        const string Withdraw = "UPDATE org.result_links SET revoked_at = now() RETURNING id";
        Assert.NotNull(await RunAsync(database.ApiConnection, Withdraw));

        await own.ExecuteAsync("UPDATE org.result_links SET revoked_at = now() WHERE tenant_id = $1", own.Id);

        Assert.Null(await RunAsync(
            database.ApiConnection, "UPDATE org.result_links SET revoked_at = NULL RETURNING id"));
    }

    /// <summary>Runs a statement for the own organization with the given role and takes it back.</summary>
    private async Task<object?> RunAsync(string role, string statement)
    {
        await using var connection = await DatabaseFixture.OpenAsync(role);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        tenant.Parameters.AddWithValue(own.Id.ToString());
        await tenant.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(Token);
    }
}
