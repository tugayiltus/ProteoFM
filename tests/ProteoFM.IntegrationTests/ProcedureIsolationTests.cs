using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class ProcedureIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.procedure_versions SET definition = '{}'")]
    [InlineData("UPDATE org.procedure_versions SET title = 'X'")]
    [InlineData("UPDATE org.procedure_versions SET number = 2")]
    [InlineData("DELETE FROM org.procedure_versions")]
    [InlineData("TRUNCATE org.procedure_versions")]
    [InlineData("DELETE FROM org.procedures")]
    [InlineData("UPDATE org.procedures SET created_at = now()")]
    [InlineData("UPDATE org.procedures SET gallery_code = 'x', gallery_version = 1")]
    public async Task NoRoleOfTheApplicationHasTheRight(string sql)
    {
        foreach (var role in new[] { database.ApiConnection, database.WorkerConnection })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(role, sql));

            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    [Fact]
    public async Task ADraftIsChangedInTheOwnOrganizationOnly()
    {
        Assert.Equal(1, await RunAsync(database.ApiConnection, "UPDATE org.procedures SET title = 'X'"));
        Assert.Equal(
            "P", await other.ExecuteAsync("SELECT title FROM org.procedures WHERE tenant_id = $1", other.Id));
    }

    [Fact]
    public async Task AVersionBelongsToAProcedureOfItsOwnOrganization()
    {
        var foreign = await other.ExecuteAsync("SELECT id FROM org.procedures WHERE tenant_id = $1", other.Id);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            database.ApiConnection,
            "INSERT INTO org.procedure_versions (tenant_id, id, procedure_id, number, title, description, definition, "
            + "published_at) VALUES (platform.current_tenant_id(), gen_random_uuid(), $1, 2, 'P', 'D', '{}', now())",
            foreign!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
    }

    [Theory]
    [InlineData("'x', NULL")]
    [InlineData("NULL, 1")]
    [InlineData("'x', 0")]
    public async Task AnOriginNamesAReadyFormAndItsVersion(string origin)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            database.ApiConnection,
            "INSERT INTO org.procedures (tenant_id, id, code, title, description, draft, is_active, created_at, version, "
            + "gallery_code, gallery_version) VALUES (platform.current_tenant_id(), gen_random_uuid(), 'O', 'O', '', "
            + $"'{{}}', true, now(), 1, {origin})"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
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
