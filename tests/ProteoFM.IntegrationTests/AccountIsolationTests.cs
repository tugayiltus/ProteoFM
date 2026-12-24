using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>People can belong to several organizations, so sharing one must not expose their account.</summary>
public sealed class AccountIsolationTests(DatabaseFixture database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SharedOrganizationShowsTheProfileButNotTheAccount()
    {
        var (shared, email) = await CreateSharedMemberAsync();

        Assert.Equal(1L, await RunAsApiAsync(shared.Id, null,
            "SELECT count(*) FROM identity.member_profiles WHERE email = $1", email));
        Assert.Equal(0L, await RunAsApiAsync(shared.Id, null,
            "SELECT count(*) FROM identity.users WHERE email = $1", email));
    }

    [Fact]
    public async Task SharedOrganizationCannotChangeTheAccount()
    {
        var (shared, email) = await CreateSharedMemberAsync();

        Assert.Null(await RunAsApiAsync(shared.Id, null,
            "UPDATE identity.users SET password_hash = 'x' WHERE email = $1 RETURNING 1", email));
    }

    [Fact]
    public async Task TokensOfAnotherPersonAreHidden()
    {
        var (shared, email) = await CreateSharedMemberAsync();
        await shared.ExecuteAsync(
            "INSERT INTO identity.user_tokens (user_id, login_provider, name, value) "
            + "SELECT id, 'local', 'AuthenticatorKey', 'secret' FROM identity.users WHERE email = $1", email);
        var userId = (Guid)(await shared.ExecuteAsync("SELECT id FROM identity.users WHERE email = $1", email))!;
        const string Count = "SELECT count(*) FROM identity.user_tokens WHERE user_id = $1";

        Assert.Equal(0L, await RunAsApiAsync(shared.Id, null, Count, userId));
        Assert.Equal(1L, await RunAsApiAsync(shared.Id, userId, Count, userId));
    }

    [Theory]
    [InlineData("INSERT INTO identity.memberships (id, tenant_id, user_id, is_active, is_emergency_admin, "
        + "created_at, version) VALUES (gen_random_uuid(), platform.current_tenant_id(), $1, true, false, now(), 1)")]
    [InlineData("UPDATE identity.memberships SET user_id = $1")]
    public async Task ApiCannotAttachAnExistingAccount(string sql)
    {
        var organization = await TestOrganization.CreateAsync(database);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => RunAsApiAsync(organization.Id, null, sql, Guid.NewGuid()));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    private async Task<(TestOrganization Shared, string Email)> CreateSharedMemberAsync()
    {
        var home = await TestOrganization.CreateAsync(database);
        var shared = await TestOrganization.CreateAsync(database);
        await shared.AddMemberAsync(home.AdminEmail, Role.Requester);
        return (shared, home.AdminEmail);
    }

    private async Task<object?> RunAsApiAsync(Guid tenantId, Guid? userId, string sql, object value)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var context = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.user_id', $2, true)", connection);
        context.Parameters.AddWithValue(tenantId.ToString());
        context.Parameters.AddWithValue(userId?.ToString() ?? string.Empty);
        await context.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(value);
        return await command.ExecuteScalarAsync(Token);
    }
}
