using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API does, so that a mistake in the application alone opens nothing.</summary>
public sealed class OnboardingIsolationTests(DatabaseFixture database)
{
    private const string AddAttempt =
        "INSERT INTO identity.onboarding_attempts (id, tenant_id, user_id, key, request_hash, created_at) "
        + "VALUES (gen_random_uuid(), platform.current_tenant_id(), $1, gen_random_uuid()::text, sha256('a'), now())";

    private const string AddEmergencyAdmin =
        "INSERT INTO identity.memberships (id, tenant_id, user_id, is_active, is_emergency_admin, created_at, version) "
        + "VALUES (gen_random_uuid(), platform.current_tenant_id(), $1, true, true, now(), 1)";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(AddAttempt)]
    [InlineData(AddEmergencyAdmin)]
    public async Task NobodyBecomesTheFounderOfAPresentOrganization(string sql)
    {
        var target = await TestOrganization.CreateAsync(database);
        var person = await PersonOfAsync(await TestOrganization.CreateAsync(database));

        var error = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(target.Id, person, sql, person));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task AnAttemptBelongsToThePersonWhoMakesIt()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var person = await PersonOfAsync(organization);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => RunAsync(Guid.NewGuid(), Guid.NewGuid(), AddAttempt, person));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task OnlyTheOwnAddressOpensAnInvitation()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var address = $"INVITED@{organization.Slug}.TEST";
        await organization.ExecuteAsync(
            "INSERT INTO identity.invitations (id, tenant_id, email, normalized_email, status, "
            + "invited_by_membership_id, created_at, expires_at, version) "
            + "SELECT gen_random_uuid(), $1, $2, $2, 'Pending', id, now(), '2099-01-01', 1 "
            + "FROM identity.memberships WHERE tenant_id = $1", organization.Id, address);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);

        Assert.Equal(1L, await CountAsync(connection, address));
        Assert.Equal(0L, await CountAsync(connection, $"COLLEAGUE@{organization.Slug}.TEST"));
        Assert.Equal(0L, await CountAsync(connection, string.Empty));
    }

    private static async Task<object?> CountAsync(NpgsqlConnection connection, string address)
    {
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var choose = new NpgsqlCommand("SELECT set_config('app.invited_address', $1, true)", connection);
        choose.Parameters.AddWithValue(address);
        await choose.ExecuteNonQueryAsync(Token);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM identity.invitations", connection);
        return await count.ExecuteScalarAsync(Token);
    }

    private static async Task<Guid> PersonOfAsync(TestOrganization organization) => (Guid)(await organization.ExecuteAsync(
        "SELECT user_id FROM identity.memberships WHERE tenant_id = $1", organization.Id))!;

    private async Task RunAsync(Guid tenantId, Guid userId, string sql, Guid value)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var choose = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.user_id', $2, true)", connection);
        choose.Parameters.AddWithValue(tenantId.ToString());
        choose.Parameters.AddWithValue(userId.ToString());
        await choose.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(value);
        await command.ExecuteNonQueryAsync(Token);
    }
}
