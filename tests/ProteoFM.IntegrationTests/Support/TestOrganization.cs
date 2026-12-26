using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Npgsql;
using ProteoFM.Migrator;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>An organization created by the real bootstrap command, with a unique slug.</summary>
public sealed class TestOrganization
{
    public const string Password = "correct-horse-battery-staple";
    private readonly DatabaseFixture database;

    private TestOrganization(DatabaseFixture database, string slug)
    {
        this.database = database;
        Slug = slug;
    }

    public string Slug { get; }

    public Guid Id { get; private set; }

    public Guid FacilityId { get; private set; }

    public string AdminEmail => $"admin@{Slug}.test";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<TestOrganization> CreateAsync(DatabaseFixture database)
    {
        ArgumentNullException.ThrowIfNull(database);
        var organization = new TestOrganization(database, $"o-{Guid.NewGuid():N}");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(database.OwnerSettings).Build();
        using var input = new StringReader(Password);
        var exitCode = await MigratorCli.RunAsync(
            ["create-tenant", "--slug", organization.Slug, "--name", "Example", "--facility-code", "HQ",
                "--facility-name", "Main site", "--admin-email", organization.AdminEmail, "--admin-name", "Admin"],
            configuration, input, TextWriter.Null, Token);
        Assert.Equal(MigratorCli.Success, exitCode);
        organization.Id = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM platform.tenants WHERE slug = $1", organization.Slug))!;
        organization.FacilityId = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.facilities WHERE tenant_id = $1", organization.Id))!;
        return organization;
    }

    /// <summary>Adds a member with <see cref="Password"/>, or joins an existing account.</summary>
    public async Task AddMemberAsync(string email, Role role)
    {
        var name = email.ToUpperInvariant();
        var hash = new PasswordHasher<User>().HashPassword(
            new User { DisplayName = email, CreatedAt = default }, Password);
        await ExecuteAsync(
            "INSERT INTO identity.users (id, user_name, normalized_user_name, email, normalized_email, "
            + "email_confirmed, password_hash, security_stamp, concurrency_stamp, phone_number_confirmed, "
            + "two_factor_enabled, lockout_enabled, access_failed_count, display_name, created_at, version) "
            + "VALUES (gen_random_uuid(), $1, $2, $1, $2, true, $3, 's', 'c', false, false, true, 0, $1, now(), 1) "
            + "ON CONFLICT (normalized_user_name) DO NOTHING", email, name, hash);
        await ExecuteAsync(
            "WITH member AS (INSERT INTO identity.memberships "
            + "(id, tenant_id, user_id, is_active, is_emergency_admin, created_at, version) "
            + "SELECT gen_random_uuid(), $1, id, true, false, now(), 1 FROM identity.users "
            + "WHERE normalized_user_name = $2 RETURNING id) "
            + "INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at) "
            + "SELECT gen_random_uuid(), $1, id, $3, $4, now() FROM member",
            Id, name, role == Role.OrgAdmin ? DBNull.Value : FacilityId, role.ToString());
    }

    /// <summary>Gives a member one more role, in the facility named.</summary>
    public Task GrantAsync(Guid membership, Guid facility, Role role) => ExecuteAsync(
        "INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at) "
        + "VALUES (gen_random_uuid(), $1, $2, $3, $4, now())", Id, membership, facility, role.ToString());

    public Task DeactivateMemberAsync(string email) => ExecuteAsync(
        "UPDATE identity.memberships SET is_active = false WHERE tenant_id = $1 "
        + "AND user_id = (SELECT id FROM identity.users WHERE email = $2)", Id, email);

    /// <summary>Takes the place of the scanner for the present files, in a test about something else.</summary>
    public Task PassFilesAsync() => ExecuteAsync(
        "UPDATE org.files SET scan_state = 'Clean', action_due_at = NULL, scanned_at = now() WHERE tenant_id = $1", Id);

    /// <summary>Uses the superuser, so that arranging and checking do not depend on the policies under test.</summary>
    public async Task<object?> ExecuteAsync(string sql, params object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.Add(value is DBNull
                ? new NpgsqlParameter { Value = value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Uuid }
                : new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteScalarAsync(Token);
    }
}
