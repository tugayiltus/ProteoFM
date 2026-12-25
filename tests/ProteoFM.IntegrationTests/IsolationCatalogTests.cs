using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Takes the tables from the catalog of the database, so that a new table is covered by itself.</summary>
public sealed class IsolationCatalogTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Api = "proteofm_api";
    private const string Worker = "proteofm_worker";
    private const string Schemas = "('platform', 'identity', 'org')";

    /// <summary>What the worker looks over while no organization is chosen: waiting events, due work and due periods.</summary>
    private static readonly string[] Discovery = ["org.sla_periods", "org.work_orders", "platform.outbox"];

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

    [Fact]
    public async Task TheSeedReachesEveryTable()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        var empty = new List<string>();
        foreach (var table in await TablesAsync(connection, "c.relkind = 'r' AND " + HasTenant))
        {
            if (await CountAsync(connection, table, own.Id) is null or 0
                || await CountAsync(connection, table, other.Id) is null or 0)
            {
                empty.Add(table);
            }
        }

        Assert.Empty(empty);
    }

    [Theory]
    [InlineData(Api)]
    [InlineData(Worker)]
    public async Task WithoutAnOrganizationThereIsNothing(string role)
    {
        await using var connection = await OpenAsync(role);
        var open = new List<string>();
        foreach (var table in await TablesAsync(connection, "c.relkind IN ('r', 'v')"))
        {
            if (await CountAsync(connection, table) is > 0)
            {
                open.Add(table);
            }
        }

        Assert.Equal(role == Worker ? Discovery : [], open);
    }

    [Theory]
    [InlineData(Api)]
    [InlineData(Worker)]
    public async Task InsideAnOrganizationTheOtherOneDoesNotExist(string role)
    {
        await using var connection = await OpenAsync(role);
        await ChooseAsync(connection, own.Id);
        var (seen, foreign) = (new List<string>(), new List<string>());
        foreach (var table in await TablesAsync(connection, "c.relkind IN ('r', 'v') AND " + HasTenant))
        {
            var mine = await CountAsync(connection, table, own.Id);
            if (mine is > 0)
            {
                seen.Add(table);
            }

            if (await CountAsync(connection, table) != mine)
            {
                foreign.Add(table);
            }
        }

        Assert.Empty(foreign);
        Assert.Superset(Discovery.ToHashSet(), seen.ToHashSet());
        Assert.Equal(1L, await CountAsync(connection, "platform.tenants"));
    }

    [Theory]
    [InlineData(Api)]
    [InlineData(Worker)]
    public async Task InsideAnOrganizationNothingOfTheOtherOneChanges(string role)
    {
        await using var connection = await OpenAsync(role);
        await ChooseAsync(connection, own.Id);
        var commands = await ReadAsync(
            connection,
            $"""
            SELECT format('UPDATE %s SET %2$I = %2$I WHERE tenant_id = $1', c.oid::regclass, (
                SELECT a.attname FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped AND a.attgenerated = ''
                    AND has_column_privilege(c.oid, a.attnum, 'UPDATE') ORDER BY a.attnum LIMIT 1))
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname IN {Schemas} AND c.relkind = 'r' AND {HasTenant} AND has_any_column_privilege(c.oid, 'UPDATE')
            UNION ALL
            SELECT format('DELETE FROM %s WHERE tenant_id = $1', c.oid::regclass)
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname IN {Schemas} AND c.relkind = 'r' AND {HasTenant} AND has_table_privilege(c.oid, 'DELETE')
            """);
        var changed = new List<string>();
        foreach (var sql in commands)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue(other.Id);
            if (await command.ExecuteNonQueryAsync(Token) != 0)
            {
                changed.Add(sql);
            }
        }

        Assert.NotEmpty(commands);
        Assert.Empty(changed);
    }

    [Fact]
    public async Task EveryTableBindsReadingAndWritingToTheOrganization()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);

        Assert.Empty(await TablesAsync(
            connection,
            $"""
            c.relkind = 'r' AND {HasTenant} AND NOT EXISTS (
                SELECT 1 FROM pg_policies p WHERE p.schemaname = n.nspname AND p.tablename = c.relname
                AND p.policyname = 'tenant_rows' AND p.cmd = 'ALL' AND p.permissive = 'PERMISSIVE'
                AND p.roles = ARRAY['public']::name[] AND p.qual = '(tenant_id = platform.current_tenant_id())'
                AND p.with_check = p.qual)
            """));
    }

    /// <summary>
    /// Each further policy that opens rows needs a person, a code or an identifier that the caller has chosen. One for
    /// the worker is bound to the chosen organization, or holds only while none is chosen.
    /// </summary>
    [Fact]
    public async Task NoFurtherPolicyOpensOtherOrganizations()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);

        Assert.Empty(await ReadAsync(
            connection,
            $"""
            SELECT schemaname || '.' || tablename || ' ' || policyname
            FROM pg_policies, unnest(ARRAY[qual, with_check]) AS rule
            WHERE schemaname IN {Schemas} AND permissive = 'PERMISSIVE' AND rule IS NOT NULL
                AND roles <> ARRAY['proteofm_owner']::name[]
                AND CASE WHEN 'proteofm_worker' = ANY(roles)
                    THEN rule !~ 'platform\.current_tenant_id\(\) IS NULL\) AND|^\(platform\.current_tenant_id\(\) IS NULL\)$'
                        AND rule !~ 'tenant_id = platform\.current_tenant_id\(\)'
                    ELSE rule !~ 'current_setting\(|current_user_id\(\)|current_tenant_id\(\)' END
            """));
    }

    [Theory]
    [InlineData("tenant_id")]
    [InlineData("facility_id", "fk_work_orders_assets_tenant_id_asset_id")]
    public async Task ARelationKeepsTheOrganizationAndTheSite(string column, params string[] guardedByATrigger)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);
        var loose = await ReadAsync(
            connection,
            """
            SELECT f.conname FROM pg_constraint f
            JOIN pg_attribute child ON child.attrelid = f.conrelid AND child.attname = $1
            JOIN pg_attribute parent ON parent.attrelid = f.confrelid AND parent.attname = $1
            WHERE f.contype = 'f' AND NOT EXISTS (
                SELECT 1 FROM unnest(f.conkey, f.confkey) AS pair(child, parent)
                WHERE pair.child = child.attnum AND pair.parent = parent.attnum)
            ORDER BY f.conname
            """,
            column);

        Assert.Equal(guardedByATrigger, loose);
    }

    private const string HasTenant =
        "EXISTS (SELECT 1 FROM pg_attribute t WHERE t.attrelid = c.oid AND t.attname = 'tenant_id' AND NOT t.attisdropped)";

    private Task<NpgsqlConnection> OpenAsync(string role) =>
        DatabaseFixture.OpenAsync(role == Worker ? database.WorkerConnection : database.ApiConnection);

    /// <summary>For the whole connection, because a refused statement would end a transaction.</summary>
    private static async Task ChooseAsync(NpgsqlConnection connection, Guid organization)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, false)", connection);
        command.Parameters.AddWithValue(organization.ToString());
        await command.ExecuteNonQueryAsync(Token);
    }

    private static Task<List<string>> TablesAsync(NpgsqlConnection connection, string condition) => ReadAsync(
        connection,
        $"""
        SELECT c.oid::regclass::text COLLATE "C" FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname IN {Schemas} AND {condition} ORDER BY 1
        """);

    private static async Task<List<string>> ReadAsync(NpgsqlConnection connection, string sql, params string[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>Counts the visible rows. Without a right on the table there is no count.</summary>
    private static async Task<long?> CountAsync(NpgsqlConnection connection, string table, Guid? organization = null)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT count(*) FROM {table}" + (organization is null ? string.Empty : " WHERE tenant_id = $1"), connection);
        if (organization is { } id)
        {
            command.Parameters.AddWithValue(id);
        }

        try
        {
            return (long)(await command.ExecuteScalarAsync(Token))!;
        }
        catch (PostgresException refused) when (refused.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
            return null;
        }
    }
}
