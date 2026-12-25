using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Migrations that change the data of organizations that are already there.</summary>
public sealed class UpgradeTests(DatabaseFixture database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APresentOrganizationGetsTheSystemTypesOnce()
    {
        var name = $"upgrade_{Guid.NewGuid():N}";
        await using (var server = await DatabaseFixture.OpenAsync(database.SuperuserConnection))
        {
            await ExecuteAsync(server, $"CREATE DATABASE {name} OWNER proteofm_owner");
        }

        var owner = new NpgsqlConnectionStringBuilder(database.OwnerConnection) { Database = name }.ConnectionString;
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("AssetLabels", Token);
        await using var connection = await DatabaseFixture.OpenAsync(
            new NpgsqlConnectionStringBuilder(database.SuperuserConnection) { Database = name }.ConnectionString);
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

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }
}
