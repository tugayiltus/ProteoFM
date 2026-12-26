using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>What the database itself refuses around the request catalog, whatever the server asks for.</summary>
public sealed class RequestCatalogIsolationTests(DatabaseFixture database) : IAsyncLifetime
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
    [InlineData("UPDATE org.request_definition_versions SET title = 'Changed'")]
    [InlineData("UPDATE org.request_definition_versions SET definition = '{}'")]
    [InlineData("DELETE FROM org.request_definition_versions")]
    [InlineData("UPDATE org.request_answer_sets SET answers = '[]'")]
    [InlineData("DELETE FROM org.request_answer_sets")]
    [InlineData("DELETE FROM org.request_definitions")]
    [InlineData("UPDATE org.request_routing_rule_versions SET rules = '[]'")]
    [InlineData("DELETE FROM org.request_routing_rule_versions")]
    [InlineData("UPDATE org.request_routes SET rule_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.request_routes")]
    [InlineData("UPDATE org.request_approval_steps SET position = 2")]
    [InlineData("DELETE FROM org.request_approval_steps")]
    [InlineData("UPDATE org.request_category_teams SET team_id = gen_random_uuid()")]
    public async Task WhatWasPublishedOrAnsweredCannotChange(string statement)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, statement));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Theory]
    [InlineData("org.request_category_teams")]
    [InlineData("org.request_definitions")]
    [InlineData("org.request_definition_versions")]
    [InlineData("org.request_answer_sets")]
    [InlineData("org.request_routings")]
    [InlineData("org.request_routing_rule_versions")]
    [InlineData("org.request_routes")]
    [InlineData("org.request_approval_steps")]
    public async Task AnOrganizationReadsOnlyItsOwnRows(string table)
    {
        var present = await own.ExecuteAsync($"SELECT count(*) FROM {table} WHERE tenant_id = $1", own.Id);

        Assert.NotEqual(0L, present);
        Assert.Equal(present, await RunAsync(database.ApiConnection, $"SELECT count(*) FROM {table}"));
    }

    [Fact]
    public async Task TheWorkerDoesNotReadDrafts()
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => RunAsync(database.WorkerConnection, "SELECT count(*) FROM org.request_definitions"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task ADecidedStepStaysAndTheWorkerDecidesNothing()
    {
        const string Decide =
            "UPDATE org.request_approval_steps SET decided_at = now(), decision = 'Approved' RETURNING id";
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.WorkerConnection, Decide));
        Assert.NotNull(await RunAsync(database.ApiConnection, Decide));

        await own.ExecuteAsync(
            "UPDATE org.request_approval_steps SET decided_at = now(), decision = 'Approved' WHERE tenant_id = $1", own.Id);

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        Assert.Null(await RunAsync(
            database.ApiConnection, "UPDATE org.request_approval_steps SET decision = 'Rejected' RETURNING id"));
    }

    /// <summary>The worker keeps a category as it is while it makes work with it. For that it needs a right to change.</summary>
    [Fact]
    public async Task TheWorkerHoldsACategoryAndDoesNotChangeIt()
    {
        Assert.NotNull(await RunAsync(database.WorkerConnection, "SELECT id FROM org.request_categories FOR SHARE"));

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => RunAsync(database.WorkerConnection, "UPDATE org.request_categories SET version = 5"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        Assert.Contains("row-level security", refused.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutAnOrganizationTheWorkerSeesOnlyOldUnusedPhotos()
    {
        const string Add =
            "INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at, scan_state, "
            + "action_due_at) VALUES ($1, gen_random_uuid(), $2, 'F', 'image/jpeg', 1, gen_random_uuid(), "
            + "now() - make_interval(hours => $3), 'Clean', NULL)";
        await own.ExecuteAsync(Add, own.Id, "Answer", 25);
        await own.ExecuteAsync(Add, own.Id, "Answer", 23);
        await own.ExecuteAsync(Add, own.Id, "Logo", 25);
        await using var connection = await DatabaseFixture.OpenAsync(database.WorkerConnection);
        await using var command = new NpgsqlCommand(
            "SELECT string_agg(purpose || ' ' || (created_at < now() - interval '1 day'), ',') FROM org.files "
            + "WHERE tenant_id = $1 AND action_due_at IS NULL", connection);
        command.Parameters.AddWithValue(own.Id);

        Assert.Equal("Answer true", await command.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task AFileOfAnotherKindDoesNotChangeItsOwner()
    {
        Assert.NotEqual(0L, await own.ExecuteAsync(
            "SELECT count(*) FROM org.files WHERE tenant_id = $1 AND purpose = 'Asset'", own.Id));

        Assert.Null(await RunAsync(
            database.ApiConnection, "UPDATE org.files SET purpose = purpose WHERE purpose = 'Asset' RETURNING id"));
    }

    [Theory]
    [InlineData(
        "org.request_categories",
        """
        INSERT INTO org.request_definitions (tenant_id, id, category_id, title, description, position, facility_ids,
            department_ids, draft, is_active, created_at, version)
        VALUES ($1, gen_random_uuid(), $2, 'S', '', 0, '{}', '{}', '{}', true, now(), 1)
        """,
        "fk_request_definitions_request_categories_tenant_id_category_id")]
    [InlineData(
        "org.request_definitions",
        """
        INSERT INTO org.request_definition_versions (tenant_id, id, definition_id, number, title, description, definition,
            published_at)
        VALUES ($1, gen_random_uuid(), $2, 2, 'S', '', '{}', now())
        """,
        "fk_request_definition_versions_request_definitions_tenant_id_d")]
    [InlineData(
        "identity.memberships",
        """
        INSERT INTO org.request_approval_steps (tenant_id, id, work_order_id, position, approver_id)
        SELECT $1, gen_random_uuid(), id,
            (SELECT max(position) + 1 FROM org.request_approval_steps WHERE tenant_id = $1), $2
        FROM org.work_orders WHERE tenant_id = $1 LIMIT 1
        """,
        "fk_request_approval_steps_memberships_tenant_id_approver_id")]
    public async Task ARelationStaysInsideItsOrganization(string table, string statement, string guard)
    {
        Assert.Null(await InsertAsync(own));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(other));

        Assert.Equal((PostgresErrorCodes.ForeignKeyViolation, guard), (refused.SqlState, refused.ConstraintName));

        async Task<object?> InsertAsync(TestOrganization target) => await own.ExecuteAsync(
            statement, own.Id,
            (Guid)(await target.ExecuteAsync($"SELECT id FROM {table} WHERE tenant_id = $1 LIMIT 1", target.Id))!);
    }

    /// <summary>Runs a statement with the rights of a program, for the own organization, and takes it back.</summary>
    private async Task<object?> RunAsync(string connectionString, string statement)
    {
        await using var connection = await DatabaseFixture.OpenAsync(connectionString);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var context = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        context.Parameters.AddWithValue(own.Id.ToString());
        await context.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(statement, connection);
        return await command.ExecuteScalarAsync(Token);
    }
}
