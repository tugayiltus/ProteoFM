using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because one command ends the sessions of every organization.</summary>
[CollectionDefinition(nameof(RunsAlone), DisableParallelization = true)]
public sealed class RunsAlone;

[Collection(nameof(RunsAlone))]
public sealed class EndSessionsTests(DatabaseFixture database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SlugEndsOnlyTheSessionsOfThatOrganization()
    {
        var first = await CreateTenantWithSessionAsync();
        var second = await CreateTenantWithSessionAsync();

        var exitCode = await RunAsync("end-sessions", "--slug", first);

        Assert.Equal(MigratorCli.Success, exitCode);
        Assert.Equal(0L, await CountSessionsAsync(first));
        Assert.Equal(1L, await CountSessionsAsync(second));
    }

    [Fact]
    public async Task AllEndsTheSessionsOfEveryOrganization()
    {
        var first = await CreateTenantWithSessionAsync();
        var second = await CreateTenantWithSessionAsync();

        var exitCode = await RunAsync("end-sessions", "--all");

        Assert.Equal(MigratorCli.Success, exitCode);
        Assert.Equal(0L, await CountSessionsAsync(first));
        Assert.Equal(0L, await CountSessionsAsync(second));
    }

    [Fact]
    public async Task UnknownSlugIsAnError() =>
        Assert.Equal(MigratorCli.Failure, await RunAsync("end-sessions", "--slug", "no-such-organization"));

    [Fact]
    public async Task MissingTargetEndsNothing()
    {
        var slug = await CreateTenantWithSessionAsync();

        Assert.Equal(MigratorCli.UsageError, await RunAsync("end-sessions"));
        Assert.Equal(1L, await CountSessionsAsync(slug));
    }

    private async Task<int> RunAsync(params string[] args)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(database.OwnerSettings).Build();
        using var input = new StringReader("correct-horse-battery-staple");
        return await MigratorCli.RunAsync(args, configuration, input, TextWriter.Null, Token);
    }

    private async Task<string> CreateTenantWithSessionAsync()
    {
        var slug = $"e-{Guid.NewGuid():N}";
        Assert.Equal(MigratorCli.Success, await RunAsync(
            "create-tenant", "--slug", slug, "--name", "Example", "--facility-code", "HQ", "--facility-name",
            "Main site", "--admin-email", $"admin@{slug}.test", "--admin-name", "Administrator"));
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var command = new NpgsqlCommand(
            "INSERT INTO identity.sessions "
            + "(id, tenant_id, user_id, key_hash, ticket, created_at, last_seen_at, expires_at) "
            + "SELECT gen_random_uuid(), m.tenant_id, m.user_id, $2, $2, now(), now(), now() + interval '1 hour' "
            + "FROM identity.memberships m JOIN platform.tenants t ON t.id = m.tenant_id WHERE t.slug = $1",
            connection);
        command.Parameters.AddWithValue(slug);
        command.Parameters.AddWithValue(RandomNumberGenerator.GetBytes(SHA256.HashSizeInBytes));
        Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
        return slug;
    }

    private async Task<long> CountSessionsAsync(string slug)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM identity.sessions s JOIN platform.tenants t ON t.id = s.tenant_id "
            + "WHERE t.slug = $1", connection);
        command.Parameters.AddWithValue(slug);
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }
}
