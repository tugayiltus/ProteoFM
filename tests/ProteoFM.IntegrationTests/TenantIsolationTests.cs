using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.IntegrationTests;

public sealed class TenantIsolationTests(DatabaseFixture database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task QueryWithoutContextReturnsNoRows()
    {
        await CreateTenantAsync();
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);

        Assert.Equal(0, await CountFacilitiesAsync(connection));
    }

    [Fact]
    public async Task DirectSqlSeesOnlyTheSelectedTenant()
    {
        var first = await CreateTenantAsync();
        await CreateTenantAsync();
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await SelectTenantAsync(connection, first);

        Assert.Equal(1, await CountFacilitiesAsync(connection));
    }

    [Fact]
    public async Task PooledConnectionForgetsThePreviousTenant()
    {
        var tenant = await CreateTenantAsync();
        var pooled = new NpgsqlConnectionStringBuilder(database.ApiConnection)
        {
            MaxPoolSize = 1,
            NoResetOnClose = true,
        }.ConnectionString;

        await using (var first = await DatabaseFixture.OpenAsync(pooled))
        {
            await using var transaction = await first.BeginTransactionAsync(Token);
            await SelectTenantAsync(first, tenant);
            Assert.Equal(1, await CountFacilitiesAsync(first));
            await transaction.CommitAsync(Token);
        }

        await using var second = await DatabaseFixture.OpenAsync(pooled);
        Assert.Equal(0, await CountFacilitiesAsync(second));
    }

    [Fact]
    public async Task WritingAnotherTenantsRowIsRejected()
    {
        var own = await CreateTenantAsync();
        var other = await CreateTenantAsync();
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await SelectTenantAsync(connection, own);
        await using var command = new NpgsqlCommand(
            "INSERT INTO org.facilities (id, tenant_id, code, name, time_zone, created_at, version) "
            + "VALUES ($1, $2, 'X', 'X', 'UTC', now(), 1)", connection);
        command.Parameters.AddWithValue(Guid.CreateVersion7());
        command.Parameters.AddWithValue(other);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task TenantSessionReadsOnlyItsTenantThroughEntityFramework()
    {
        var first = await CreateTenantAsync();
        await CreateTenantAsync();
        var current = new TenantContext();
        await using var context = new ProteoDbContext(
            ProteoDbContextFactory.CreateOptions(database.ApiConnection), current);
        var session = new TenantSession(context, current);

        var tenants = await session.ExecuteAsync(
            new TenantScope(first, null),
            token => context.Facilities.Select(facility => facility.TenantId).ToListAsync(token),
            Token);

        Assert.Equal([first], tenants);
        Assert.Empty(await context.Facilities.ToListAsync(Token));
    }

    [Theory]
    [InlineData("proteofm_api")]
    [InlineData("proteofm_worker")]
    public async Task RuntimeRoleOwnsNothingAndCannotBypassIsolation(string role)
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);
        await using var command = new NpgsqlCommand(
            "SELECT NOT rolsuper AND NOT rolbypassrls "
            + "AND NOT EXISTS (SELECT 1 FROM pg_class WHERE relowner = pg_roles.oid) "
            + "FROM pg_roles WHERE rolname = $1", connection);
        command.Parameters.AddWithValue(role);

        Assert.Equal(true, await command.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task EveryProductTableForcesRowLevelSecurity()
    {
        await using var connection = await DatabaseFixture.OpenAsync(database.OwnerConnection);
        await using var command = new NpgsqlCommand(
            "SELECT coalesce(string_agg(c.oid::regclass::text, ', '), '') FROM pg_class c "
            + "JOIN pg_namespace n ON n.oid = c.relnamespace "
            + "WHERE n.nspname IN ('platform', 'identity', 'org') AND c.relkind = 'r' "
            + "AND NOT (c.relrowsecurity AND c.relforcerowsecurity)", connection);

        Assert.Equal(string.Empty, await command.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task LocationViewKeepsTheRightsOfTheCaller()
    {
        var own = await CreateTenantAsync();
        await CreateTenantAsync();
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var read = new NpgsqlCommand("SELECT count(*) FROM org.location_nodes", connection);

        Assert.Equal(0L, await read.ExecuteScalarAsync(Token));
        await SelectTenantAsync(connection, own);
        Assert.Equal(1L, await read.ExecuteScalarAsync(Token));
    }

    [Fact]
    public async Task DepartmentsAndTeamsStayInTheirTenant()
    {
        var own = await CreateTenantAsync();
        var other = await TestOrganization.CreateAsync(database);
        await other.ExecuteAsync(
            """
            WITH person AS (SELECT id FROM identity.memberships WHERE tenant_id = $1),
            department AS (
                INSERT INTO org.departments (tenant_id, id, code, name, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'D', 'D', true, now(), 1) RETURNING id),
            team AS (
                INSERT INTO org.teams (tenant_id, id, facility_id, name, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), $2, 'T', true, now(), 1) RETURNING id),
            department_member AS (
                INSERT INTO org.department_members (tenant_id, department_id, membership_id)
                SELECT $1, department.id, person.id FROM department, person)
            INSERT INTO org.team_members (tenant_id, team_id, membership_id)
            SELECT $1, team.id, person.id FROM team, person
            """, other.Id, other.FacilityId);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var read = new NpgsqlCommand(
            """
            SELECT array[(SELECT count(*) FROM org.departments), (SELECT count(*) FROM org.department_members),
                (SELECT count(*) FROM org.teams), (SELECT count(*) FROM org.team_members)]
            """, connection);

        await SelectTenantAsync(connection, other.Id);
        var seen = (long[])(await read.ExecuteScalarAsync(Token))!;
        await SelectTenantAsync(connection, own);
        var hidden = (long[])(await read.ExecuteScalarAsync(Token))!;

        Assert.Equal([1L, 1L, 1L, 1L], seen);
        Assert.Equal([0L, 0L, 0L, 0L], hidden);
    }

    private static async Task SelectTenantAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        command.Parameters.AddWithValue(tenantId.ToString());
        await command.ExecuteScalarAsync(Token);
    }

    private static async Task<long> CountFacilitiesAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand("SELECT count(*) FROM org.facilities", connection);
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    private async Task<Guid> CreateTenantAsync()
    {
        var tenantId = Guid.CreateVersion7();
        var current = new TenantContext();
        await using var context = new ProteoDbContext(
            ProteoDbContextFactory.CreateOptions(database.OwnerConnection), current);
        await new TenantSession(context, current).ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            var now = DateTimeOffset.UtcNow;
            context.Add(new Tenant { Id = tenantId, Slug = $"t-{tenantId:N}", Name = "Tenant", CreatedAt = now });
            context.Add(new Facility
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                Code = "HQ",
                Name = "Main",
                CreatedAt = now,
            });
            return await context.SaveChangesAsync(token);
        }, Token);
        return tenantId;
    }
}
