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
    [InlineData("UPDATE org.procedure_files SET file_id = gen_random_uuid()")]
    [InlineData("UPDATE org.procedure_version_files SET file_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.procedure_version_files")]
    [InlineData("TRUNCATE org.procedure_version_files")]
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

    /// <summary>The version keeps the link, and the link keeps the file.</summary>
    [Theory]
    [InlineData("DELETE FROM org.files WHERE purpose = 'Procedure'")]
    [InlineData("DELETE FROM org.procedure_files")]
    public async Task TheFileOfAVersionCannotGo(string sql)
    {
        foreach (var role in new[] { database.ApiConnection, database.WorkerConnection })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(role, sql));

            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        }
    }

    [Fact]
    public async Task AProcedureHasFilesOfItsOwnOrganizationOnly()
    {
        var foreign = await other.ExecuteAsync(
            "SELECT id FROM org.files WHERE tenant_id = $1 AND purpose = 'Procedure'", other.Id);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            database.ApiConnection,
            "INSERT INTO org.procedure_files (tenant_id, procedure_id, file_id) SELECT tenant_id, id, $1 FROM org.procedures",
            foreign!));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
    }

    [Fact]
    public async Task AVersionUsesFilesOfItsOwnProcedureOnly()
    {
        var file = await own.ExecuteAsync(
            "INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at, action_due_at) "
            + "VALUES ($1, gen_random_uuid(), 'Procedure', 'F', 'application/pdf', 1, gen_random_uuid(), now(), "
            + "'2099-01-01Z') RETURNING id", own.Id);
        await own.ExecuteAsync(
            "WITH second AS (INSERT INTO org.procedures (tenant_id, id, code, title, description, draft, is_active, "
            + "created_at, version) VALUES ($1, gen_random_uuid(), 'P-2', 'P', 'D', '{}', true, now(), 1) RETURNING id) "
            + "INSERT INTO org.procedure_files (tenant_id, procedure_id, file_id) SELECT $1, id, $2 FROM second",
            own.Id, file!);

        foreach (var procedure in new[] { "version.procedure_id", "link.procedure_id" })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
                database.ApiConnection,
                "INSERT INTO org.procedure_version_files (tenant_id, version_id, procedure_id, file_id) "
                + $"SELECT version.tenant_id, version.id, {procedure}, link.file_id "
                + "FROM org.procedure_versions version, org.procedure_files link WHERE link.file_id = $1",
                file!));

            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        }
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

    /// <summary>The seed has one draft of a plan in each organization.</summary>
    [Fact]
    public async Task APlanNamesAProcedureOfItsOwnOrganizationAndOnlyTheServerWritesIt()
    {
        const string Name = "UPDATE org.maintenance_plan_revisions SET procedure_id = $1";
        const string Find = "SELECT id FROM org.procedures WHERE tenant_id = $1";
        var mine = (await own.ExecuteAsync(Find, own.Id))!;
        var foreign = (await other.ExecuteAsync(Find, other.Id))!;

        var crossing = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, Name, foreign));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, crossing.SqlState);
        var worker = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection, Name, mine));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, worker.SqlState);

        Assert.Equal(1, await RunAsync(database.ApiConnection, Name, mine));
        Assert.Equal(0L, await other.ExecuteAsync(
            "SELECT count(*) FROM org.maintenance_plan_revisions WHERE tenant_id = $1 AND procedure_id IS NOT NULL",
            other.Id));

        await own.ExecuteAsync(
            "UPDATE org.maintenance_plan_revisions SET published_at = now(), published_by = created_by "
            + "WHERE tenant_id = $1", own.Id);
        Assert.Equal(0, await RunAsync(
            database.ApiConnection, "UPDATE org.maintenance_plan_revisions SET procedure_id = NULL"));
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
