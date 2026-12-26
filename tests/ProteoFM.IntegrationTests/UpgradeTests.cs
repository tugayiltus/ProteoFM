using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Migrations that change what is already there: the data of organizations, or rules of the database.</summary>
public sealed class UpgradeTests(DatabaseFixture database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APresentOrganizationGetsTheSystemTypesOnce()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("AssetLabels", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
            VALUES (gen_random_uuid(), 'a', 'A', 'en', 'UTC', now(), 1),
                (gen_random_uuid(), 'b', 'B', 'en', 'UTC', now(), 1)
            """);

        await context.Database.MigrateAsync("WorkCatalog", Token);

        await using var count = new NpgsqlCommand(
            "SELECT array[count(*), count(DISTINCT tenant_id), count(DISTINCT key)] FROM org.work_types", connection);
        var counts = (long[])(await count.ExecuteScalarAsync(Token))!;
        Assert.Equal([16L, 2L, 8L], counts);
    }

    [Fact]
    public Task TheIntegrityMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("PdfMail", "Integrity");

    [Fact]
    public Task ThePersonalDataMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Integrity", "PersonalData");

    private async Task GoForthAndBackAsync(string earlier, string migration)
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync(earlier, Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync(migration, Token);
        var after = await DescribeAsync(connection);
        await context.Database.MigrateAsync(earlier, Token);
        Assert.Equal(before, await DescribeAsync(connection));
        await context.Database.MigrateAsync(migration, Token);

        Assert.NotEqual(before, after);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    /// <summary>The policies, triggers, functions, views, rights on columns, constraints and indexes of the database.</summary>
    private static async Task<List<string>> DescribeAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT rule COLLATE "C" FROM (
                SELECT concat_ws(' ', 'policy', schemaname, tablename, policyname, permissive, roles::text, cmd,
                    'using', qual, 'check', with_check) AS rule FROM pg_policies
                UNION ALL SELECT pg_get_triggerdef(oid) FROM pg_trigger WHERE NOT tgisinternal
                UNION ALL SELECT pg_get_functiondef(oid) FROM pg_proc
                    WHERE prokind = 'f' AND pronamespace::regnamespace::text IN ('platform', 'identity', 'org')
                UNION ALL SELECT concat_ws(' ', schemaname, viewname, definition) FROM pg_views
                    WHERE schemaname IN ('platform', 'identity', 'org')
                UNION ALL SELECT concat_ws(' ', grantee, privilege_type, table_schema, table_name, column_name)
                    FROM information_schema.column_privileges WHERE grantee IN ('proteofm_api', 'proteofm_worker')
                UNION ALL SELECT concat_ws(' ', conrelid::regclass, conname, pg_get_constraintdef(oid)) FROM pg_constraint
                    WHERE connamespace::regnamespace::text IN ('platform', 'identity', 'org')
                UNION ALL SELECT indexdef FROM pg_indexes WHERE schemaname IN ('platform', 'identity', 'org')) rules
            ORDER BY 1
            """, connection);
        var rules = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
        {
            rules.Add(reader.GetString(0));
        }

        return rules;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }
}
