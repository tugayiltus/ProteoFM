using Npgsql;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Holds a row of an organization, so that a request that needs it has to wait.</summary>
public sealed class HeldOrganization : IAsyncDisposable
{
    private readonly NpgsqlConnection connection;
    private readonly NpgsqlTransaction transaction;
    private readonly TestOrganization organization;

    private HeldOrganization(NpgsqlConnection connection, NpgsqlTransaction transaction, TestOrganization organization)
    {
        this.connection = connection;
        this.transaction = transaction;
        this.organization = organization;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<HeldOrganization> HoldAsync(DatabaseFixture database, TestOrganization organization)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(organization);
        var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        var held = new HeldOrganization(connection, await connection.BeginTransactionAsync(Token), organization);
        await held.ExecuteAsync("SELECT 1 FROM platform.tenants WHERE id = $1 FOR NO KEY UPDATE", organization.Id);
        return held;
    }

    /// <summary>Does what closing an account does in the database, up to the moment before the commit.</summary>
    public static async Task<HeldOrganization> HoldClosingAccountAsync(
        DatabaseFixture database, TestOrganization organization, string email)
    {
        ArgumentNullException.ThrowIfNull(database);
        var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        var held = new HeldOrganization(connection, await connection.BeginTransactionAsync(Token), organization);
        await held.ExecuteAsync("SELECT 1 FROM identity.users WHERE email = $1 FOR UPDATE", email);
        await held.ExecuteAsync("UPDATE identity.users SET closed_at = now() WHERE email = $1", email);
        return held;
    }

    /// <summary>Adds a record that nobody sees yet. A request that adds the same one has to wait for the end.</summary>
    public static async Task<HeldOrganization> HoldRecordAsync(
        DatabaseFixture database, TestOrganization organization, string insert, params object[] values)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(values);
        var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        var held = new HeldOrganization(connection, await connection.BeginTransactionAsync(Token), organization);
        await held.ExecuteAsync(insert, values);
        return held;
    }

    /// <summary>Waits until a request is blocked and makes the held change visible.</summary>
    /// <param name="meanwhile">What happens while the request waits.</param>
    public async Task CommitWhenBlockedAsync(Action? meanwhile = null)
    {
        await WaitForBlockedRequestAsync();
        meanwhile?.Invoke();
        await transaction.CommitAsync(Token);
    }

    /// <summary>Waits until a request is blocked, changes something else and then lets the request go on.</summary>
    public async Task ChangeWhenBlockedAsync(string change, params object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        await WaitForBlockedRequestAsync();
        await ExecuteAsync(change, values);
        await transaction.CommitAsync(Token);
    }

    /// <summary>Waits until a request is blocked, takes every role from the person and lets the request go on.</summary>
    public async Task EndRolesAsync(string email)
    {
        await WaitForBlockedRequestAsync();
        await ExecuteAsync(
            "DELETE FROM identity.role_assignments a USING identity.memberships m, identity.users u "
            + "WHERE a.membership_id = m.id AND m.user_id = u.id AND a.tenant_id = $1 AND u.email = $2",
            organization.Id, email);
        await transaction.CommitAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        await connection.DisposeAsync();
    }

    private async Task ExecuteAsync(string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        await command.ExecuteNonQueryAsync(Token);
    }

    /// <summary>Waits until a request is blocked, and keeps holding.</summary>
    public async Task WaitForBlockedRequestAsync()
    {
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid)))",
            connection);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!(bool)(await command.ExecuteScalarAsync(limit.Token))!)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
        }
    }
}
