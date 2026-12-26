using Microsoft.Extensions.Configuration;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;

namespace ProteoFM.IntegrationTests;

/// <summary>The migrator commands that a restore uses.</summary>
public sealed class RestoredCopyTests(DatabaseFixture database)
{
    private const string OldHash = "sha256(uuid_send($1))";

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
        Assert.Equal(1L, await CountCodesAsync(untouched));
        // The administrator still sees the invitation and can send it again.
        Assert.Equal("Pending", await restored.ExecuteAsync(
            "SELECT status FROM identity.invitations WHERE tenant_id = $1", restored.Id));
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
        return organization;
    }

    private static async Task<string> ReadStampAsync(TestOrganization organization) =>
        (string)(await organization.ExecuteAsync(
            "SELECT security_stamp FROM identity.users WHERE email = $1", organization.AdminEmail))!;

    private static async Task<long> CountCodesAsync(TestOrganization organization) =>
        (long)(await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND code_hash IS NOT NULL",
            organization.Id))!;

    private Task<(int ExitCode, string Output)> RunAsync(params string[] args) => RunAsync(database.OwnerSettings, args);

    private static async Task<(int ExitCode, string Output)> RunAsync(
        Dictionary<string, string?> settings, params string[] args)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        await using var output = new StringWriter();
        var exitCode = await MigratorCli.RunAsync(args, configuration, TextReader.Null, output, Token);
        return (exitCode, output.ToString());
    }
}
