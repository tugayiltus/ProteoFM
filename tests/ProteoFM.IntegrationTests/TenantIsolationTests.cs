using System.Security.Cryptography;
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
    public async Task InvitationsOpenOnlyToTheirTenantAndTheirCode()
    {
        var own = await CreateTenantAsync();
        var other = await TestOrganization.CreateAsync(database);
        var hash = RandomNumberGenerator.GetBytes(32);
        await other.ExecuteAsync(
            """
            WITH invitation AS (
                INSERT INTO identity.invitations (tenant_id, id, email, normalized_email, status, code_hash,
                    invited_by_membership_id, created_at, expires_at, version)
                SELECT $1, gen_random_uuid(), $3, upper($3), 'Pending', $4, id, now(), now(), 1
                FROM identity.memberships WHERE tenant_id = $1 RETURNING id)
            INSERT INTO identity.invitation_grants (tenant_id, id, invitation_id, facility_id, role)
            SELECT $1, gen_random_uuid(), id, $2, 'Planner' FROM invitation
            """, other.Id, other.FacilityId, other.AdminEmail, hash);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var read = new NpgsqlCommand(
            """
            SELECT array[(SELECT count(*) FROM identity.invitations), (SELECT count(*) FROM identity.invitation_grants),
                (SELECT count(*) FROM identity.users)]
            """, connection);
        await using var present = new NpgsqlCommand(
            "SELECT set_config('app.invitation_code_hash', $1, true)", connection);
        present.Parameters.AddWithValue(string.Empty);

        await SelectTenantAsync(connection, other.Id);
        var inside = await read.ExecuteScalarAsync(Token);
        await SelectTenantAsync(connection, own);
        var outside = await read.ExecuteScalarAsync(Token);
        present.Parameters[0].Value = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await present.ExecuteNonQueryAsync(Token);
        var guessed = await read.ExecuteScalarAsync(Token);
        present.Parameters[0].Value = Convert.ToHexString(hash);
        await present.ExecuteNonQueryAsync(Token);
        var withCode = await read.ExecuteScalarAsync(Token);

        Assert.Equal(new long[] { 1, 1, 0 }, inside);
        Assert.Equal(new long[] { 0, 0, 0 }, outside);
        Assert.Equal(new long[] { 0, 0, 0 }, guessed);
        Assert.Equal(new long[] { 1, 0, 1 }, withCode);
    }

    [Fact]
    public async Task ImportsBelongToTheirTenantAndTheWorkerSeesNoValueOfARow()
    {
        var own = await CreateTenantAsync();
        var other = await TestOrganization.CreateAsync(database);
        await other.ExecuteAsync(
            """
            WITH batch AS (
                INSERT INTO org.import_batches (tenant_id, id, facility_id, created_by_membership_id, kind, file_hash,
                    mapping_hash, source_hash, status, row_count, valid_count, invalid_count, skipped_count, error_count,
                    created_at, version)
                SELECT $1, gen_random_uuid(), $2, id, 'Locations', '\x01', '\x01', '\x01', 'Ready', 1, 1, 0, 0, 0,
                    now(), 1
                FROM identity.memberships WHERE tenant_id = $1 RETURNING id)
            INSERT INTO org.import_rows (tenant_id, batch_id, position, status, data, issues)
            SELECT $1, id, 1, 'New', '[]', '[]' FROM batch
            """, other.Id, other.FacilityId);
        const string Count =
            """
            SELECT array[(SELECT count(*) FROM org.import_batches WHERE tenant_id = $1),
                (SELECT count(batch_id) FROM org.import_rows WHERE tenant_id = $1)]
            """;
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var read = new NpgsqlCommand(Count, connection);
        read.Parameters.AddWithValue(other.Id);
        await SelectTenantAsync(connection, other.Id);
        var inside = await read.ExecuteScalarAsync(Token);
        await SelectTenantAsync(connection, own);
        var outside = await read.ExecuteScalarAsync(Token);

        await using var workerConnection = await DatabaseFixture.OpenAsync(database.WorkerConnection);
        await using var find = new NpgsqlCommand(Count, workerConnection);
        find.Parameters.AddWithValue(other.Id);
        var worker = await find.ExecuteScalarAsync(Token);
        await using var values = new NpgsqlCommand("SELECT data FROM org.import_rows", workerConnection);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => values.ExecuteScalarAsync(Token));

        Assert.Equal(new long[] { 1, 1 }, inside);
        Assert.Equal(new long[] { 0, 0 }, outside);
        Assert.Equal(new long[] { 1, 0 }, worker);
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Theory]
    [InlineData("INSERT INTO identity.memberships (id, tenant_id, user_id, is_active, is_emergency_admin, created_at, version) "
        + "VALUES (gen_random_uuid(), $1, $2, true, false, now(), 1)")]
    [InlineData("INSERT INTO identity.memberships (id, tenant_id, user_id, is_active, is_emergency_admin, created_at, version) "
        + "VALUES (gen_random_uuid(), $1, platform.current_user_id(), true, $2 IS NOT NULL, now(), 1)")]
    public async Task NobodyBecomesAMemberThroughSomebodyElse(string insert)
    {
        var own = await CreateTenantAsync();
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await SelectTenantAsync(connection, own);
        await using var choose = new NpgsqlCommand("SELECT set_config('app.user_id', $1, true)", connection);
        choose.Parameters.AddWithValue(Guid.CreateVersion7().ToString());
        await choose.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(insert, connection);
        command.Parameters.AddWithValue(own);
        command.Parameters.AddWithValue(Guid.CreateVersion7());

        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        Assert.Contains("own_new_membership", refused.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task JoiningOpensOnlyToItsTenantAndItsCode()
    {
        var own = await CreateTenantAsync();
        var other = await TestOrganization.CreateAsync(database);
        var (linkHash, proofHash) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
        await FileRequestAsync(other, linkHash);
        await other.ExecuteAsync(
            """
            INSERT INTO identity.join_proofs (tenant_id, id, join_link_id, email, normalized_email, code_hash, created_at,
                expires_at)
            SELECT $1, gen_random_uuid(), id, $2, upper($2), $3, now(), now()
            FROM identity.join_links WHERE tenant_id = $1
            """, other.Id, other.AdminEmail, proofHash);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);

        await SelectTenantAsync(connection, other.Id);
        var inside = await CountJoiningAsync(connection, []);
        await SelectTenantAsync(connection, own);
        var outside = await CountJoiningAsync(connection, []);
        var guessed = await CountJoiningAsync(connection, RandomNumberGenerator.GetBytes(32));
        var withLink = await CountJoiningAsync(connection, linkHash);
        var withProof = await CountJoiningAsync(connection, proofHash);

        Assert.Equal(new long[] { 1, 1, 1, 0 }, inside);
        Assert.Equal(new long[] { 0, 0, 0, 0 }, outside);
        Assert.Equal(new long[] { 0, 0, 0, 0 }, guessed);
        Assert.Equal(new long[] { 1, 0, 0, 0 }, withLink);
        Assert.Equal(new long[] { 0, 1, 0, 1 }, withProof);
    }

    [Fact]
    public async Task PhoneCodesAndNumbersOpenOnlyToTheirTenant()
    {
        const string Rows =
            "SELECT array[(SELECT count(*) FROM identity.phone_codes), (SELECT count(*) FROM identity.invitations), "
            + "(SELECT count(*) FROM identity.member_profiles WHERE phone_number IS NOT NULL)]";
        var own = await CreateTenantAsync();
        var other = await TestOrganization.CreateAsync(database);
        var hash = RandomNumberGenerator.GetBytes(32);
        await other.ExecuteAsync(
            """
            WITH code AS (
                INSERT INTO identity.phone_codes (tenant_id, id, subject_id, phone, tries, created_at, expires_at)
                VALUES ($1, gen_random_uuid(), gen_random_uuid(), '+12025550123', 0, now(), now()))
            INSERT INTO identity.invitations (tenant_id, id, phone, phone_code_hash, status, invited_by_membership_id,
                created_at, expires_at, version)
            SELECT $1, gen_random_uuid(), '+12025550123', $2, 'Pending', id, now(), now(), 1
            FROM identity.memberships WHERE tenant_id = $1 AND is_emergency_admin
            """, other.Id, hash);
        await other.ExecuteAsync(
            "UPDATE identity.users SET phone_number = '+12025550123', phone_number_confirmed = true WHERE email = $1",
            other.AdminEmail);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);

        await SelectTenantAsync(connection, other.Id);
        var inside = await CountAsync([]);
        await SelectTenantAsync(connection, own);
        var outside = await CountAsync([]);
        var guessed = await CountAsync(RandomNumberGenerator.GetBytes(32));
        var withCode = await CountAsync(hash);

        Assert.Equal([1, 1, 1], inside);
        Assert.Equal([0, 0, 0], outside);
        Assert.Equal([0, 0, 0], guessed);
        Assert.Equal([0, 1, 0], withCode);

        async Task<long[]> CountAsync(byte[] code)
        {
            await using var present = new NpgsqlCommand(
                "SELECT set_config('app.invitation_phone_code_hash', $1, true)", connection);
            present.Parameters.AddWithValue(Convert.ToHexString(code));
            await present.ExecuteNonQueryAsync(Token);
            await using var read = new NpgsqlCommand(Rows, connection);
            return (long[])(await read.ExecuteScalarAsync(Token))!;
        }
    }

    [Theory]
    [InlineData("Pending", false, true)]
    [InlineData("Pending", true, false)]
    [InlineData("Approved", false, false)]
    [InlineData("Rejected", false, false)]
    public async Task OnlyAnOpenRequestLetsAnAdministratorAddItsPerson(string status, bool emergency, bool allowed)
    {
        var organization = await TestOrganization.CreateAsync(database);
        var person = await FileRequestAsync(organization, RandomNumberGenerator.GetBytes(32), status);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await SelectTenantAsync(connection, organization.Id);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO identity.memberships (id, tenant_id, user_id, is_active, is_emergency_admin, created_at, version)
            VALUES (gen_random_uuid(), $1, $2, true, $3, now(), 1)
            """, connection);
        command.Parameters.AddWithValue(organization.Id);
        command.Parameters.AddWithValue(person);
        command.Parameters.AddWithValue(emergency);

        var refused = await Record.ExceptionAsync(() => command.ExecuteNonQueryAsync(Token));

        Assert.Equal(allowed ? null : PostgresErrorCodes.InsufficientPrivilege, (refused as PostgresException)?.SqlState);
        Assert.Equal(allowed, refused is null);
    }

    [Fact]
    public async Task NobodyFilesARequestForSomebodyElse()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var person = await FileRequestAsync(organization, RandomNumberGenerator.GetBytes(32), "Rejected");
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await SelectTenantAsync(connection, organization.Id);
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO identity.join_requests (tenant_id, id, join_link_id, user_id, facility_id, role, email,
                display_name, status, created_at, version)
            SELECT tenant_id, gen_random_uuid(), join_link_id, $1, facility_id, role, email, display_name, 'Pending',
                now(), 1
            FROM identity.join_requests
            """, connection);
        command.Parameters.AddWithValue(person);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        Assert.Contains("own_new_request", refused.MessageText, StringComparison.Ordinal);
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

    [Fact]
    public async Task CategoriesAndAssetsStayInTheirTenant()
    {
        var own = await CreateTenantAsync();
        var other = await TestOrganization.CreateAsync(database);
        await other.ExecuteAsync(
            """
            WITH category AS (
                INSERT INTO org.asset_categories (tenant_id, id, code, name, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'C', 'C', true, now(), 1) RETURNING id),
            definition AS (
                INSERT INTO org.asset_attribute_definitions
                    (tenant_id, id, category_id, key, "group", label, type, options, is_required, position, is_active)
                SELECT $1, gen_random_uuid(), category.id, 'k', 'Physical', 'K', 'Text', '{}', false, 0, true
                FROM category RETURNING id),
            asset AS (
                INSERT INTO org.assets (tenant_id, id, facility_id, category_id, code, name, criticality,
                    operating_status, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), $2, category.id, 'A', 'A', 'Low', 'NotTracked', true, now(), 1
                FROM category RETURNING id),
            file AS (
                INSERT INTO org.files (tenant_id, id, purpose, asset_id, name, content_type, size, created_by, created_at)
                SELECT $1, gen_random_uuid(), 'Asset', asset.id, 'F', 'application/pdf', 1, gen_random_uuid(), now()
                FROM asset),
            label AS (
                INSERT INTO org.asset_labels (tenant_id, id, asset_id, code, created_at)
                SELECT $1, gen_random_uuid(), asset.id, left(md5(random()::text), 10), now() FROM asset),
            site_label AS (
                INSERT INTO org.location_labels (tenant_id, id, facility_id, code, created_at)
                VALUES ($1, gen_random_uuid(), $2, left(md5(random()::text), 10), now()))
            INSERT INTO org.asset_attribute_values (tenant_id, asset_id, definition_id, value)
            SELECT $1, asset.id, definition.id, 'v' FROM definition, asset
            """, other.Id, other.FacilityId);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var read = new NpgsqlCommand(
            """
            SELECT array[(SELECT count(*) FROM org.asset_categories),
                (SELECT count(*) FROM org.asset_attribute_definitions),
                (SELECT count(*) FROM org.asset_attribute_values), (SELECT count(*) FROM org.assets),
                (SELECT count(*) FROM org.files), (SELECT count(*) FROM org.asset_labels),
                (SELECT count(*) FROM org.location_labels)]
            """, connection);

        await SelectTenantAsync(connection, other.Id);
        var seen = (long[])(await read.ExecuteScalarAsync(Token))!;
        await SelectTenantAsync(connection, own);
        var hidden = (long[])(await read.ExecuteScalarAsync(Token))!;

        Assert.Equal([1L, 1L, 1L, 1L, 1L, 1L, 1L], seen);
        Assert.Equal([0L, 0L, 0L, 0L, 0L, 0L, 0L], hidden);
    }

    [Fact]
    public async Task WorkAndItsCatalogsStayInTheirTenant()
    {
        var person = Guid.NewGuid();
        var own = await CreateTenantAsync();
        var other = await TestOrganization.CreateAsync(database);
        await other.ExecuteAsync(
            """
            WITH category AS (
                INSERT INTO org.request_categories (tenant_id, id, name, priority, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'C', 'Low', true, now(), 1)),
            code AS (
                INSERT INTO org.closure_codes (tenant_id, id, name, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'C', true, now(), 1)),
            calendar AS (
                INSERT INTO org.work_calendars (tenant_id, id, series_id, number, name, time_zone, hours, holidays,
                    created_at, version)
                VALUES ($1, gen_random_uuid(), gen_random_uuid(), 1, 'C', 'UTC',
                    '[{"day":1,"fromMinute":0,"toMinute":60}]', '{}', now(), 1) RETURNING id),
            policy AS (
                INSERT INTO org.sla_policies (tenant_id, id, number, calendar_series_id, targets, pausing_reasons,
                    created_at, version)
                SELECT $1, gen_random_uuid(), 1, id, '[]', '{}', now(), 1 FROM calendar RETURNING id),
            counter AS (INSERT INTO org.work_order_counters (tenant_id, year, last) VALUES ($1, 2026, 1)),
            template AS (
                INSERT INTO org.work_order_templates (tenant_id, id, name, title, description, work_type_id, priority,
                    is_active, created_at, version)
                SELECT $1, gen_random_uuid(), 'T', 'T', 'D', id, 'Low', true, now(), 1
                FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection'),
            work AS (INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, facility_id, work_type_id,
                priority, title, description, created_by, created_at, version)
            SELECT $1, gen_random_uuid(), 2026, 1, false, 'Open', $2, id, 'Low', 'T', 'D', gen_random_uuid(), now(), 1
            FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection' RETURNING id),
            period AS (
                INSERT INTO org.sla_periods (tenant_id, id, work_order_id, policy_id, calendar_id, started_at,
                    is_reopened, priority, paused_time)
                SELECT $1, gen_random_uuid(), work.id, policy.id, calendar.id, now(), false, 'Low', interval '0'
                FROM work, policy, calendar),
            recurrence AS (
                INSERT INTO org.work_order_recurrences (tenant_id, id, source_id, latest_id, number, mode, unit, every,
                    anchor_on, created_by, created_at)
                SELECT $1, gen_random_uuid(), id, id, 1, 'Closing', 'Day', 1, current_date, gen_random_uuid(), now()
                FROM work),
            rules AS (INSERT INTO org.escalation_rule_sets (tenant_id, id, levels, created_at, version)
                VALUES ($1, gen_random_uuid(), '[]', now(), 1)),
            escalation AS (
                INSERT INTO org.escalations (tenant_id, id, work_order_id, recipients, reason, actor_user_id, created_at)
                SELECT $1, gen_random_uuid(), id, '{}', 'R', gen_random_uuid(), now() FROM work),
            comment AS (
                INSERT INTO org.work_order_comments (tenant_id, id, work_order_id, author_id, text, mentioned_ids,
                    created_at)
                SELECT $1, gen_random_uuid(), id, $3, 'T', '{}', now() FROM work),
            notification AS (
                INSERT INTO org.notifications (tenant_id, id, user_id, work_order_id, kind, event_key, created_at)
                SELECT $1, gen_random_uuid(), $3, id, 'Assigned', 'K', now() FROM work),
            preference AS (
                INSERT INTO org.notification_preferences (tenant_id, user_id, comments, mentions, overdue, status, email)
                VALUES ($1, $3, true, true, true, true, true))
            INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at)
            SELECT $1, gen_random_uuid(), id, gen_random_uuid(), 'Timer', now() FROM work
            """, other.Id, other.FacilityId, person);
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var read = new NpgsqlCommand(
            """
            SELECT array[(SELECT count(*) FROM org.request_categories), (SELECT count(*) FROM org.work_types),
                (SELECT count(*) FROM org.work_orders), (SELECT count(*) FROM org.work_order_counters),
                (SELECT count(*) FROM org.work_order_templates), (SELECT count(*) FROM org.time_entries),
                (SELECT count(*) FROM org.closure_codes), (SELECT count(*) FROM org.work_calendars),
                (SELECT count(*) FROM org.sla_policies), (SELECT count(*) FROM org.sla_periods),
                (SELECT count(*) FROM org.work_order_recurrences),
                (SELECT count(*) FROM org.escalation_rule_sets), (SELECT count(*) FROM org.escalations),
                (SELECT count(*) FROM org.work_order_comments), (SELECT count(*) FROM org.notifications),
                (SELECT count(*) FROM org.notification_preferences)]
            """, connection);

        await SelectUserAsync(connection, person);
        await SelectTenantAsync(connection, other.Id);
        var seen = (long[])(await read.ExecuteScalarAsync(Token))!;
        await SelectTenantAsync(connection, own);
        var hidden = (long[])(await read.ExecuteScalarAsync(Token))!;

        await SelectTenantAsync(connection, other.Id);
        await SelectUserAsync(connection, Guid.NewGuid());
        var ofColleague = (long[])(await read.ExecuteScalarAsync(Token))!;

        Assert.Equal([1L, 15L, 1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L], seen);
        Assert.Equal([0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L, 0L], hidden);

        // Notifications and preferences belong to one person, also inside the organization.
        Assert.Equal([1L, 0L, 0L], ofColleague[^3..]);
    }

    /// <summary>Counts links, proofs, requests and accounts that are visible to who presents this code.</summary>
    private static async Task<long[]> CountJoiningAsync(NpgsqlConnection connection, byte[] hash)
    {
        await using var present = new NpgsqlCommand("SELECT set_config('app.join_code_hash', $1, true)", connection);
        present.Parameters.AddWithValue(Convert.ToHexString(hash));
        await present.ExecuteNonQueryAsync(Token);
        await using var read = new NpgsqlCommand(
            """
            SELECT array[(SELECT count(*) FROM identity.join_links), (SELECT count(*) FROM identity.join_proofs),
                (SELECT count(*) FROM identity.join_requests), (SELECT count(*) FROM identity.users)]
            """, connection);
        return (long[])(await read.ExecuteScalarAsync(Token))!;
    }

    private static async Task SelectUserAsync(NpgsqlConnection connection, Guid userId)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.user_id', $1, true)", connection);
        command.Parameters.AddWithValue(userId.ToString());
        await command.ExecuteScalarAsync(Token);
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

    /// <summary>Files a request of a person who belongs to another organization only.</summary>
    private async Task<Guid> FileRequestAsync(TestOrganization organization, byte[] linkHash, string status = "Pending")
    {
        var home = await TestOrganization.CreateAsync(database);
        return (Guid)(await organization.ExecuteAsync(
            """
            WITH link AS (
                INSERT INTO identity.join_links (tenant_id, id, facility_id, role, code_hash, created_at, expires_at,
                    max_uses, uses, version)
                VALUES ($1, gen_random_uuid(), $2, 'Requester', $3, now(), now(), 1, 1, 1) RETURNING id)
            INSERT INTO identity.join_requests (tenant_id, id, join_link_id, user_id, facility_id, role, email,
                display_name, status, created_at, version)
            SELECT $1, gen_random_uuid(), link.id, users.id, $2, 'Requester', users.email, users.display_name, $5,
                now(), 1
            FROM link, identity.users WHERE users.email = $4 RETURNING user_id
            """, organization.Id, organization.FacilityId, linkHash, home.AdminEmail, status))!;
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
