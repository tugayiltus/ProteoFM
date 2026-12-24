using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class BootstrapTests(DatabaseFixture database)
{
    private const string FirstPassword = "first-correct-horse-battery";
    private const string SecondPassword = "second-correct-horse-battery";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreatesTenantFacilityAndEmergencyAdministrator()
    {
        var slug = NewSlug();

        var result = await RunAsync(slug, $"admin@{slug}.test", FirstPassword);

        Assert.Equal(MigratorCli.Success, result.ExitCode);
        Assert.Equal(1L, await ScalarAsync(
            "SELECT count(*) FROM platform.tenants t JOIN org.facilities f ON f.tenant_id = t.id "
            + "JOIN identity.memberships m ON m.tenant_id = t.id AND m.is_active AND m.is_emergency_admin "
            + "JOIN identity.role_assignments r ON r.membership_id = m.id AND r.role = 'OrgAdmin' WHERE t.slug = $1",
            slug));
    }

    [Fact]
    public async Task RepeatKeepsTheFirstPasswordAndAddsNothing()
    {
        var slug = NewSlug();
        var email = $"admin@{slug}.test";
        await RunAsync(slug, email, FirstPassword);

        var repeat = await RunAsync(slug, email, SecondPassword);

        Assert.Equal(MigratorCli.Success, repeat.ExitCode);
        Assert.Equal(PasswordVerificationResult.Success, await VerifyAsync(email, FirstPassword));
        Assert.Equal(PasswordVerificationResult.Failed, await VerifyAsync(email, SecondPassword));
        Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM platform.tenants WHERE slug = $1", slug));
    }

    [Fact]
    public async Task ConcurrentRunsCreateOneTenant()
    {
        var slug = NewSlug();

        var results = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => RunAsync(slug, $"admin@{slug}.test", FirstPassword)));

        Assert.All(results, result => Assert.Equal(MigratorCli.Success, result.ExitCode));
        Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM platform.tenants WHERE slug = $1", slug));
    }

    [Fact]
    public async Task NeverPrintsThePassword()
    {
        var slug = NewSlug();

        var result = await RunAsync(slug, $"admin@{slug}.test", FirstPassword);

        Assert.DoesNotContain(FirstPassword, result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WeakPasswordCreatesNothing()
    {
        var slug = NewSlug();

        var result = await RunAsync(slug, $"admin@{slug}.test", "short");

        Assert.Equal(MigratorCli.Failure, result.ExitCode);
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM platform.tenants WHERE slug = $1", slug));
    }

    [Fact]
    public async Task AccountOfAnotherTenantIsNotReusedSilently()
    {
        var first = NewSlug();
        var second = NewSlug();
        var email = $"admin@{first}.test";
        await RunAsync(first, email, FirstPassword);

        var result = await RunAsync(second, email, SecondPassword);

        Assert.Equal(MigratorCli.Failure, result.ExitCode);
        Assert.Equal(PasswordVerificationResult.Success, await VerifyAsync(email, FirstPassword));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM platform.tenants WHERE slug = $1", second));
    }

    [Fact]
    public async Task LastEmergencyAdministratorCannotBeDeactivated()
    {
        var slug = NewSlug();
        await RunAsync(slug, $"admin@{slug}.test", FirstPassword);

        var error = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync(
            "UPDATE identity.memberships SET is_active = false "
            + "WHERE tenant_id = (SELECT id FROM platform.tenants WHERE slug = $1) RETURNING 1", slug));

        Assert.Equal("ck_memberships_last_emergency_admin", error.ConstraintName);
    }

    private static string NewSlug() => $"b-{Guid.NewGuid():N}";

    private async Task<(int ExitCode, string Output)> RunAsync(string slug, string email, string password)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(database.OwnerSettings).Build();
        await using var output = new StringWriter();
        using var input = new StringReader(password);
        var exitCode = await MigratorCli.RunAsync(
            ["create-tenant", "--slug", slug, "--name", "Example", "--facility-code", "HQ", "--facility-name",
                "Main site", "--admin-email", email, "--admin-name", "Administrator"],
            configuration, input, output, Token);
        return (exitCode, output.ToString());
    }

    private async Task<PasswordVerificationResult> VerifyAsync(string email, string password)
    {
        var hash = (string)(await ScalarAsync("SELECT password_hash FROM identity.users WHERE email = $1", email))!;
        var user = new User { DisplayName = string.Empty, CreatedAt = default };
        return new PasswordHasher<User>().VerifyHashedPassword(user, hash, password);
    }

    // The superuser checks the stored rows without the policies under test.
    private async Task<object?> ScalarAsync(string sql, string parameter)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(parameter);
        return await command.ExecuteScalarAsync(Token);
    }
}
