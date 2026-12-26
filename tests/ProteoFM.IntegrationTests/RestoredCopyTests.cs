using Microsoft.Extensions.Configuration;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;

namespace ProteoFM.IntegrationTests;

/// <summary>The migrator commands that a restore uses.</summary>
public sealed class RestoredCopyTests(DatabaseFixture database)
{
    private const string OldHash = "sha256(uuid_send($1))";
    private const string PhoneInvitation =
        "INSERT INTO identity.invitations (id, tenant_id, phone, status, phone_code_hash, invited_by_membership_id, "
        + $"created_at, expires_at, version) SELECT gen_random_uuid(), $1, '+905000000001', 'Pending', {OldHash}, id, "
        + "now(), now() + interval '7 days', 1 FROM identity.memberships WHERE tenant_id = $1";
    private const string PhoneCode =
        "INSERT INTO identity.phone_codes (id, tenant_id, subject_id, phone, code_hash, code_key, tries, created_at, "
        + $"expires_at) VALUES (gen_random_uuid(), $1, gen_random_uuid(), '+905000000002', {OldHash}, '\\x01', 2, now(), "
        + "now() + interval '10 minutes')";
    private const string WorkingCodes =
        "SELECT (SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND code_hash IS NOT NULL) "
        + "+ (SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND phone_code_hash IS NOT NULL) "
        + "+ (SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1 "
        + "AND (code_hash IS NOT NULL OR code_key IS NOT NULL))";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InvalidatedLinksStopOnlyInThatOrganization()
    {
        var restored = await CreateWithLinksAsync();
        var untouched = await CreateWithLinksAsync();
        var stamp = await ReadStampAsync(restored);
        var otherStamp = await ReadStampAsync(untouched);

        var (exitCode, _) = await RunAsync("invalidate-links", "--slug", restored.Slug);

        Assert.Equal(MigratorCli.Success, exitCode);
        Assert.NotEqual(stamp, await ReadStampAsync(restored));
        Assert.Equal(otherStamp, await ReadStampAsync(untouched));
        Assert.Equal(0L, await CountCodesAsync(restored));
        Assert.Equal(3L, await CountCodesAsync(untouched));
        // The administrator still sees both invitations and can send them again.
        Assert.Equal(2L, await restored.ExecuteAsync(
            "SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND status = 'Pending'", restored.Id));
        // The message still counts for the limits.
        Assert.Equal(1L, await restored.ExecuteAsync(
            "SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1 AND phone = '+905000000002' AND tries = 2",
            restored.Id));
        Assert.Equal(1L, await restored.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'links.invalidated'",
            restored.Id));
    }

    [Fact]
    public async Task ARegistrationIsForgottenWithItsLinkAndItsMail()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        var settings = new Dictionary<string, string?>(database.OwnerSettings)
        {
            ["Database:Name"] = new NpgsqlConnectionStringBuilder(owner).Database,
        };
        Assert.Equal(MigratorCli.Success, (await RunAsync(settings, "migrate")).ExitCode);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await using var insert = new NpgsqlCommand(
            "INSERT INTO identity.registrations (id, email, normalized_email, locale, code_hash, mail_attempts, "
            + "next_mail_at, created_at, expires_at) VALUES "
            + "(gen_random_uuid(), 'a@b.test', 'A@B.TEST', 'en', '\\x01', 0, NULL, now(), now() + interval '1 day'), "
            + "(gen_random_uuid(), 'c@d.test', 'C@D.TEST', 'en', NULL, 0, now(), now(), now() + interval '1 day')",
            connection);
        Assert.Equal(2, await insert.ExecuteNonQueryAsync(Token));

        var (exitCode, _) = await RunAsync(settings, "invalidate-links", "--all");

        await using var count = new NpgsqlCommand("SELECT count(*) FROM identity.registrations", connection);
        Assert.Equal(MigratorCli.Success, exitCode);
        Assert.Equal(0L, await count.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task CodesSentByTextMessageStopInEveryOrganization()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        var settings = new Dictionary<string, string?>(database.OwnerSettings)
        {
            ["Database:Name"] = new NpgsqlConnectionStringBuilder(owner).Database,
        };
        Assert.Equal(MigratorCli.Success, (await RunAsync(settings, "migrate")).ExitCode);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        var organizations = new List<Guid>();
        foreach (var slug in new[] { "first", "second" })
        {
            Assert.Equal(MigratorCli.Success, (await RunAsync(
                settings, "create-tenant", "--slug", slug, "--name", "Example", "--facility-code", "HQ",
                "--facility-name", "Main site", "--admin-email", $"admin@{slug}.test", "--admin-name", "Admin")).ExitCode);
            await using var find = new NpgsqlCommand("SELECT id FROM platform.tenants WHERE slug = $1", connection);
            find.Parameters.AddWithValue(slug);
            var id = (Guid)(await find.ExecuteScalarAsync(Token))!;
            await RunSqlAsync(connection, PhoneInvitation, id);
            await RunSqlAsync(connection, PhoneCode, id);
            Assert.Equal(2L, await RunSqlAsync(connection, WorkingCodes, id));
            organizations.Add(id);
        }

        var (exitCode, _) = await RunAsync(settings, "invalidate-links", "--all");

        Assert.Equal(MigratorCli.Success, exitCode);
        foreach (var id in organizations)
        {
            Assert.Equal(0L, await RunSqlAsync(connection, WorkingCodes, id));
        }
    }

    [Fact]
    public async Task KnownMigrationsAreThoseOfAFreshDatabase()
    {
        var organization = await TestOrganization.CreateAsync(database);

        var (exitCode, output) = await RunAsync("migrations");

        Assert.Equal(MigratorCli.Success, exitCode);
        Assert.Equal(
            await organization.ExecuteAsync(
                "SELECT string_agg(migration_id, ',' ORDER BY migration_id COLLATE \"C\") "
                + "FROM migrations.schema_migrations"),
            string.Join(',', output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
    }

    private async Task<TestOrganization> CreateWithLinksAsync()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await organization.ExecuteAsync(
            "INSERT INTO identity.invitations (id, tenant_id, email, normalized_email, status, code_hash, "
            + $"invited_by_membership_id, created_at, expires_at, version) SELECT gen_random_uuid(), $1, 'a@b.test', "
            + $"'A@B.TEST', 'Pending', {OldHash}, id, now(), now() + interval '7 days', 1 FROM identity.memberships "
            + "WHERE tenant_id = $1", organization.Id);
        await organization.ExecuteAsync(PhoneInvitation, organization.Id);
        await organization.ExecuteAsync(PhoneCode, organization.Id);
        return organization;
    }

    private static async Task<string> ReadStampAsync(TestOrganization organization) =>
        (string)(await organization.ExecuteAsync(
            "SELECT security_stamp FROM identity.users WHERE email = $1", organization.AdminEmail))!;

    private static async Task<long> CountCodesAsync(TestOrganization organization) =>
        (long)(await organization.ExecuteAsync(WorkingCodes, organization.Id))!;

    private static async Task<object?> RunSqlAsync(NpgsqlConnection connection, string sql, Guid tenantId)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(tenantId);
        return await command.ExecuteScalarAsync(Token);
    }

    private Task<(int ExitCode, string Output)> RunAsync(params string[] args) => RunAsync(database.OwnerSettings, args);

    private static async Task<(int ExitCode, string Output)> RunAsync(
        Dictionary<string, string?> settings, params string[] args)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        await using var output = new StringWriter();
        // Only create-tenant reads it.
        using var input = new StringReader(TestOrganization.Password);
        var exitCode = await MigratorCli.RunAsync(args, configuration, input, output, Token);
        return (exitCode, output.ToString());
    }
}
