using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The database refuses a relation to another organization or site, whatever the application checks before.</summary>
public sealed class CrossingRelationTests(DatabaseFixture database)
{
    /// <summary>
    /// The statement points a record of the organization $1 at the site $2 to the target $3. The table says where the
    /// target is found.
    /// </summary>
    private static readonly Dictionary<string, (string Table, string Statement)> Relations = new()
    {
        ["team of new work"] = ("org.teams", NewWork("team_id")),
        ["location of new work"] = ("org.locations", NewWork("location_id")),
        ["asset of new work"] = ("org.assets", NewWork("asset_id")),
        ["team of work"] = ("org.teams", ChangedWork("team_id")),
        ["location of work"] = ("org.locations", ChangedWork("location_id")),
        ["asset of work"] = ("org.assets", ChangedWork("asset_id")),
        ["parent of a location"] = (
            "org.locations",
            """
            INSERT INTO org.locations (tenant_id, id, facility_id, parent_id, kind, code, name, is_active, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, 'Area', 'N', 'N', true, now(), 1)
            """),
        ["parent of an asset"] = ("org.assets", NewAsset("parent_id")),
        ["location of an asset"] = ("org.locations", NewAsset("location_id")),
        ["link of a join request"] = (
            "identity.join_links",
            """
            INSERT INTO identity.join_requests (tenant_id, id, facility_id, join_link_id, user_id, role, email,
                display_name, status, created_at, version)
            VALUES ($1, gen_random_uuid(), $2, $3, platform.current_user_id(), 'Requester', 'n@example.test', 'N',
                'Pending', now(), 1)
            """),
        ["policy of a service level"] = (
            "org.sla_policies",
            """
            INSERT INTO org.sla_periods (tenant_id, id, work_order_id, policy_id, calendar_id, started_at, is_reopened,
                priority, paused_time, ended_at, outcome)
            SELECT $1, gen_random_uuid(), work.id, $3, calendar.id, now(), false, 'Low', interval '0', now(), 'Cancelled'
            FROM org.work_orders work, org.work_calendars calendar WHERE work.facility_id = $2
            """),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Names => [.. Relations.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public async Task ARelationStaysInsideItsOrganizationAndItsSite(string name)
    {
        var (table, statement) = Relations[name];
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        await FillAsync(other);

        Assert.Null(await TryAsync(own, statement, await TargetAsync(own, table, own.FacilityId)));
        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation,
            await TryAsync(own, statement, await TargetAsync(own, table, await SecondSiteAsync(own))));
        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation,
            await TryAsync(own, statement, await TargetAsync(other, table, other.FacilityId)));
    }

    /// <summary>A policy without a site is for the whole organization.</summary>
    [Fact]
    public async Task APolicyOfTheOrganizationServesEverySite()
    {
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        await FillAsync(other);
        var statement = Relations["policy of a service level"].Statement;

        Assert.Null(await TryAsync(own, statement, await TargetAsync(own, "org.sla_policies", null)));
        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation,
            await TryAsync(own, statement, await TargetAsync(other, "org.sla_policies", null)));
    }

    /// <summary>A record without a site of its own still stays inside its organization.</summary>
    [Fact]
    public async Task AFileBelongsToAnAssetOfItsOrganization()
    {
        const string File =
            """
            INSERT INTO org.files (tenant_id, id, purpose, asset_id, name, content_type, size, created_by, created_at)
            VALUES ($1, $2, 'Asset', $3, 'N', 'application/pdf', 1, gen_random_uuid(), now())
            """;
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await FillAsync(own);
        await FillAsync(other);

        Assert.Null(await TryAsync(own, File, await TargetAsync(own, "org.assets", own.FacilityId)));
        Assert.Equal(
            PostgresErrorCodes.ForeignKeyViolation,
            await TryAsync(own, File, await TargetAsync(other, "org.assets", other.FacilityId)));
    }

    private static string NewWork(string column) =>
        $"""
        INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, facility_id, {column},
            work_type_id, priority, title, description, created_by, created_at, version)
        SELECT $1, gen_random_uuid(), 2026, 2, false, 'Open', $2, $3, id, 'Low', 'N', 'N', gen_random_uuid(), now(), 1
        FROM org.work_types WHERE key = 'inspection'
        """;

    private static string ChangedWork(string column) =>
        $"UPDATE org.work_orders SET {column} = $3 WHERE tenant_id = $1 AND facility_id = $2";

    private static string NewAsset(string column) =>
        $"""
        INSERT INTO org.assets (tenant_id, id, facility_id, {column}, category_id, code, name, criticality,
            operating_status, is_active, created_at, version)
        SELECT $1, gen_random_uuid(), $2, $3, id, 'N', 'N', 'Low', 'NotTracked', true, now(), 1
        FROM org.asset_categories
        """;

    /// <summary>Adds a second site, and a target of each kind to it. The seed has none of the policies with a site.</summary>
    private static async Task FillAsync(TestOrganization organization)
    {
        await IsolationSeed.FillAsync(organization);
        await organization.ExecuteAsync(
            """
            WITH site AS (
                INSERT INTO org.facilities (tenant_id, id, code, name, time_zone, created_at, version)
                VALUES ($1, gen_random_uuid(), 'SECOND', 'Second', 'UTC', now(), 1) RETURNING id),
            team AS (
                INSERT INTO org.teams (tenant_id, id, facility_id, name, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), id, 'S', true, now(), 1 FROM site),
            location AS (
                INSERT INTO org.locations (tenant_id, id, facility_id, kind, code, name, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), id, 'Area', 'S', 'S', true, now(), 1 FROM site),
            asset AS (
                INSERT INTO org.assets (tenant_id, id, facility_id, category_id, code, name, criticality,
                    operating_status, is_active, created_at, version)
                SELECT $1, gen_random_uuid(), site.id, category.id, 'S', 'S', 'Low', 'NotTracked', true, now(), 1
                FROM site, org.asset_categories category WHERE category.tenant_id = $1),
            link AS (
                INSERT INTO identity.join_links (tenant_id, id, facility_id, role, code_hash, created_at, expires_at,
                    max_uses, uses, version)
                SELECT $1, gen_random_uuid(), id, 'Requester', sha256(gen_random_uuid()::text::bytea), now(), now(),
                    1, 0, 1 FROM site)
            INSERT INTO org.sla_policies (tenant_id, id, facility_id, number, calendar_series_id, targets,
                pausing_reasons, created_at, version)
            SELECT $1, gen_random_uuid(), place.id, 1, calendar.id, '[]', '{}', now(), 1
            FROM (SELECT id FROM site UNION ALL SELECT $2) place, org.work_calendars calendar
            WHERE calendar.tenant_id = $1
            """,
            organization.Id,
            organization.FacilityId);
    }

    private static async Task<Guid> SecondSiteAsync(TestOrganization organization) =>
        (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.facilities WHERE tenant_id = $1 AND code = 'SECOND'", organization.Id))!;

    private static async Task<Guid> TargetAsync(TestOrganization organization, string table, Guid? site)
    {
        var place = site is { } id ? $"facility_id = '{id}'" : "facility_id IS NULL";
        return (Guid)(await organization.ExecuteAsync(
            $"SELECT id FROM {table} WHERE tenant_id = $1 AND {place}", organization.Id))!;
    }

    /// <summary>Runs the statement with the role of the API. The answer is the error of the database, if there is one.</summary>
    private async Task<string?> TryAsync(TestOrganization organization, string statement, Guid target)
    {
        var person = (Guid)(await organization.ExecuteAsync(
            "SELECT user_id FROM identity.memberships WHERE tenant_id = $1", organization.Id))!;
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using (var choose = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.user_id', $2, true)", connection, transaction))
        {
            choose.Parameters.AddWithValue(organization.Id.ToString());
            choose.Parameters.AddWithValue(person.ToString());
            await choose.ExecuteNonQueryAsync(Token);
        }

        await using var command = new NpgsqlCommand(statement, connection, transaction);
        command.Parameters.AddWithValue(organization.Id);
        command.Parameters.AddWithValue(organization.FacilityId);
        command.Parameters.AddWithValue(target);
        try
        {
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
            await transaction.CommitAsync(Token);
            return null;
        }
        catch (PostgresException refused)
        {
            return refused.SqlState;
        }
    }
}
