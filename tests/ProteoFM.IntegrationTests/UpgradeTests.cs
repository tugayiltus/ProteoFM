using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Migrations that change what is already there: the data of organizations, or rules of the database.</summary>
public sealed class UpgradeTests(DatabaseFixture database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APresentOrganizationGetsTheSystemTypesOnce()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("AssetLabels", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
            VALUES (gen_random_uuid(), 'a', 'A', 'en', 'UTC', now(), 1),
                (gen_random_uuid(), 'b', 'B', 'en', 'UTC', now(), 1)
            """);

        await context.Database.MigrateAsync("WorkCatalog", Token);

        await using var count = new NpgsqlCommand(
            "SELECT array[count(*), count(DISTINCT tenant_id), count(DISTINCT key)] FROM org.work_types", connection);
        var counts = (long[])(await count.ExecuteScalarAsync(Token))!;
        Assert.Equal([16L, 2L, 8L], counts);
    }

    [Fact]
    public Task TheIntegrityMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("PdfMail", "Integrity");

    [Fact]
    public Task ThePersonalDataMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Integrity", "PersonalData");

    [Fact]
    public Task TheTrialMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("MaintenancePlans", "TrialPeriods");

    [Fact]
    public Task TheLocationLabelsMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("TrialPeriods", "LocationLabels");

    [Fact]
    public Task TheProceduresMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("LocationLabels", "Procedures");

    [Fact]
    public Task TheProcedureUseMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Procedures", "ProcedureUse");

    [Fact]
    public Task TheProcedureOriginsMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("MaintenanceProcedures", "ProcedureOrigins");

    [Fact]
    public Task TheRequestCatalogMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("ProcedureOrigins", "RequestCatalog");

    [Fact]
    public Task TheOperationsMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Results", "Operations");

    [Fact]
    public Task TheMetersMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Findings", "Meters");

    [Fact]
    public Task TheMeasurementsMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Controls", "Measurements");

    [Fact]
    public Task TheResultsMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Measurements", "Results");

    [Fact]
    public async Task TheWayBackStopsWhileALocationHasFiles()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("LocationLabels", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            WITH tenant AS (
                INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
                VALUES (gen_random_uuid(), 'a', 'A', 'en', 'UTC', now(), 1) RETURNING id),
            facility AS (
                INSERT INTO org.facilities (tenant_id, id, code, name, time_zone, is_active, created_at, version)
                SELECT id, gen_random_uuid(), 'F', 'F', 'UTC', true, now(), 1 FROM tenant RETURNING tenant_id, id)
            INSERT INTO org.files
                (tenant_id, id, purpose, owner_facility_id, name, content_type, size, created_by, created_at)
            SELECT tenant_id, gen_random_uuid(), 'Location', id, 'F', 'application/pdf', 1, gen_random_uuid(), now()
            FROM facility
            """);
        var before = await DescribeAsync(connection);

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("TrialPeriods", Token));

        Assert.Contains("files of locations", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        await ExecuteAsync(connection, "DELETE FROM org.files");
        await context.Database.MigrateAsync("TrialPeriods", Token);
        Assert.NotEqual(before, await DescribeAsync(connection));
    }

    private async Task GoForthAndBackAsync(string earlier, string migration)
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync(earlier, Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync(migration, Token);
        var after = await DescribeAsync(connection);
        await context.Database.MigrateAsync(earlier, Token);
        Assert.Equal(before, await DescribeAsync(connection));
        await context.Database.MigrateAsync(migration, Token);

        Assert.NotEqual(before, after);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public async Task TheOnboardingMigrationKeepsPresentOrganizationsAndRunsAgain()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("PersonalData", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
            VALUES (gen_random_uuid(), 'a', 'A', 'en', 'UTC', now(), 1)
            """);
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync("Onboarding", Token);
        var after = await DescribeAsync(connection);
        await using var present = new NpgsqlCommand(
            "SELECT count(*) FROM platform.tenants WHERE slug = 'a' AND sector IS NULL AND NOT is_tour_open", connection);
        Assert.Equal(1L, await present.ExecuteScalarAsync(Token));
        await context.Database.MigrateAsync("PersonalData", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        await context.Database.MigrateAsync("Onboarding", Token);

        Assert.NotEqual(before, after);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public async Task FilesFromBeforeTheScannerStayAndWait()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Integrity", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            WITH tenant AS (
                INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
                VALUES (gen_random_uuid(), 'a', 'A', 'en', 'UTC', now(), 1) RETURNING id)
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at)
            SELECT id, gen_random_uuid(), 'Logo', 'logo.png', 'image/png', 1, gen_random_uuid(), now() FROM tenant
            """);
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync("FileScanning", Token);

        const string Waiting = "SELECT count(*) FROM org.files WHERE name = 'logo.png' AND scan_state = 'Waiting' "
            + "AND scan_attempts = 0 AND action_due_at <= now() AND scanned_at IS NULL";
        Assert.Equal(1L, await ReadAsync(connection, Waiting));

        // The server before this version may still run for a moment. It does not know the new columns.
        await ExecuteAsync(connection,
            """
            WITH tenant AS (
                INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
                VALUES (gen_random_uuid(), 'b', 'B', 'en', 'UTC', now(), 1) RETURNING id)
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at)
            SELECT id, gen_random_uuid(), 'Logo', 'logo.png', 'image/png', 1, gen_random_uuid(), now() FROM tenant
            """);
        Assert.Equal(2L, await ReadAsync(connection, Waiting));

        await context.Database.MigrateAsync("Integrity", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(2L, await ReadAsync(connection, "SELECT count(*) FROM org.files"));
    }

    [Fact]
    public async Task OpenImagesFromBeforeThePreviewsAreScannedOnceMore()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("FileScanning", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            WITH tenant AS (
                INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
                SELECT gen_random_uuid(), slug, slug, 'en', 'UTC', now(), 1
                FROM (VALUES ('open'), ('harmful'), ('document')) AS organization (slug) RETURNING id, slug)
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at,
                scan_state, action_due_at)
            SELECT id, gen_random_uuid(), 'Logo', slug,
                CASE slug WHEN 'document' THEN 'application/pdf' ELSE 'image/png' END, 1, gen_random_uuid(), now(),
                CASE slug WHEN 'harmful' THEN 'Refused' ELSE 'Clean' END,
                CASE slug WHEN 'harmful' THEN now() END
            FROM tenant
            """);

        await context.Database.MigrateAsync("FilePreviews", Token);

        Assert.Equal(
            "document Clean, harmful Refused, open Waiting",
            await ReadAsync(connection, "SELECT string_agg(name || ' ' || scan_state, ', ' ORDER BY name) FROM org.files"));
        Assert.Equal(true, await ReadAsync(
            connection, "SELECT relforcerowsecurity FROM pg_class WHERE oid = 'org.files'::regclass"));
    }

    [Fact]
    public Task TheRoutingMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("RequestCatalog", "RequestRouting");

    [Fact]
    public Task TheMigrationOfTheGuestsLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("RequestRouting", "GuestRequests");

    /// <summary>Without a rule and without a step, the planners approve it like before.</summary>
    [Fact]
    public async Task AWaitingRequestSurvivesTheRoutingUpgrade()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("RequestCatalog", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
            VALUES (gen_random_uuid(), 'a', 'A', 'en', 'UTC', now(), 1);
            INSERT INTO org.facilities (tenant_id, id, code, name, time_zone, created_at, version)
            SELECT id, gen_random_uuid(), 'F', 'F', 'UTC', now(), 1 FROM platform.tenants;
            INSERT INTO org.work_types (tenant_id, id, key, is_active, created_at, version)
            SELECT id, gen_random_uuid(), 'other', true, now(), 1 FROM platform.tenants;
            INSERT INTO org.request_categories (tenant_id, id, name, priority, is_active, created_at, version)
            SELECT id, gen_random_uuid(), 'C', 'Low', true, now(), 1 FROM platform.tenants;
            INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, facility_id, work_type_id,
                category_id, priority, title, description, created_by, created_at, version)
            SELECT site.tenant_id, gen_random_uuid(), 2026, 1, true, 'PendingApproval', site.id, type.id, category.id,
                'Low', 'T', 'D', gen_random_uuid(), now(), 1
            FROM org.facilities AS site, org.work_types AS type, org.request_categories AS category;
            """);
        const string Request = "SELECT to_jsonb(work)::text FROM org.work_orders AS work";
        var before = await ReadAsync(connection, Request);

        await context.Database.MigrateAsync("RequestRouting", Token);

        Assert.NotNull(before);
        Assert.Equal(before, await ReadAsync(connection, Request));
        Assert.Equal(0L, await ReadAsync(
            connection,
            "SELECT (SELECT count(*) FROM org.request_routes) + (SELECT count(*) FROM org.request_approval_steps)"));
        await context.Database.MigrateAsync("RequestCatalog", Token);
        Assert.Equal(before, await ReadAsync(connection, Request));
    }

    [Fact]
    public async Task APresentPlanStaysWithoutAProcedureAndTheWayBackKeepsIt()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("ProcedureUse", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        // Only the revision matters here, so the rows that it refers to are left out.
        await ExecuteAsync(connection,
            """
            SET session_replication_role = replica;
            INSERT INTO org.maintenance_plan_revisions (tenant_id, id, plan_id, number, title, description, work_type_id,
                category_id, priority, estimate_minutes, assignee_id, unit, every, starts_on, local_minute, time_zone,
                months, skipped_days, warning_days, created_by, created_at, published_at, published_by)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 'Grease the pump', 'D', gen_random_uuid(),
                gen_random_uuid(), 'Low', 60, gen_random_uuid(), 'Day', 1, '2099-01-01', 0, 'UTC', '{}', '{}', 0,
                gen_random_uuid(), now(), now(), gen_random_uuid());
            """);
        var before = await DescribeAsync(connection);
        const string Present = "SELECT to_jsonb(r) - 'procedure_id' FROM org.maintenance_plan_revisions r";
        var plan = await ReadAsync(connection, Present);

        await context.Database.MigrateAsync("MaintenanceProcedures", Token);
        var after = await DescribeAsync(connection);
        Assert.Equal(1L, await ReadAsync(
            connection, "SELECT count(*) FROM org.maintenance_plan_revisions WHERE procedure_id IS NULL"));
        Assert.Contains("proteofm_api UPDATE org maintenance_plan_revisions procedure_id", after);
        Assert.DoesNotContain("proteofm_worker UPDATE org maintenance_plan_revisions procedure_id", after);
        await ExecuteAsync(connection, "UPDATE org.maintenance_plan_revisions SET procedure_id = gen_random_uuid()");

        await context.Database.MigrateAsync("ProcedureUse", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(plan, await ReadAsync(connection, Present));

        await context.Database.MigrateAsync("MaintenanceProcedures", Token);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public async Task PresentFilesStayWhenInspectionsComeAndGo()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("GuestRequests", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        // Only the files matter here, so the organization that they belong to is left out.
        const string AddFile =
            """
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at, action_due_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), '{0}', 'F', 'application/pdf', 1, gen_random_uuid(), now(), now())
            """;
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(connection, AddFile.Replace("{0}", "Procedure", StringComparison.Ordinal));
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync("Inspections", Token);
        var after = await DescribeAsync(connection);
        Assert.Contains("proteofm_worker UPDATE org inspection_evidence file_id", after);
        Assert.DoesNotContain("proteofm_worker UPDATE org inspection_evidence note", after);
        Assert.Contains("proteofm_api UPDATE org inspections heading", after);
        Assert.Contains("proteofm_worker UPDATE org inspection_programs next_at", after);
        Assert.DoesNotContain("proteofm_worker UPDATE org inspection_programs name", after);
        await context.Database.MigrateAsync("GuestRequests", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal("Procedure", await ReadAsync(connection, "SELECT string_agg(purpose, ', ') FROM org.files"));

        await context.Database.MigrateAsync("Inspections", Token);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public async Task TheWayBackStopsWhileSomethingNeedsInspections()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Inspections", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddFile =
            """
            INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at, action_due_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'Inspection', 'F', 'image/jpeg', 1, gen_random_uuid(), now(), now())
            """;
        const string AddInspection =
            """
            INSERT INTO org.inspections (tenant_id, id, facility_id, procedure_version_id, assignee_id, status, created_by,
                created_at, answers_version, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Open',
                gen_random_uuid(), now(), 0, 1)
            """;
        const string AddDraft =
            """
            INSERT INTO org.procedures (tenant_id, id, code, title, description, draft, is_active, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'P', 'P', '',
                '{"sections": [{"fields": [{"label": "A"}, {"label": "B", "isCritical": true}]}]}', true, now(), 1)
            """;
        const string AddVersion =
            """
            INSERT INTO org.procedure_versions (tenant_id, id, procedure_id, number, title, description, definition, published_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 'P', '',
                '{"sections": [{"fields": [{"label": "A", "weight": 1}]}]}', now())
            """;
        const string AddProgram =
            """
            INSERT INTO org.inspection_programs (tenant_id, id, facility_id, name, unit, every, starts_on, local_minute,
                time_zone, months, skipped_days, window_minutes, is_active, last_on, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'R', 'Day', 1, '2099-01-01', 0, 'UTC', '{}', '{}',
                60, false, '2098-12-31', gen_random_uuid(), now(), 1)
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.files", AddFile, "inspections or their files"),
            ("org.inspections", AddInspection, "inspections or their files"),
            ("org.inspection_programs", AddProgram, "rounds of inspections"),
            ("org.procedures", AddDraft, "procedures with marks"),
            ("org.procedure_versions", AddVersion, "procedures with marks"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("GuestRequests", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await ExecuteAsync(connection, AddVersion.Replace(", \"weight\": 1", "", StringComparison.Ordinal));
        await context.Database.MigrateAsync("GuestRequests", Token);
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.procedure_versions"));
    }

    [Fact]
    public async Task PresentWorkStaysWithoutFieldRulesAndTheWayBackStopsWhileSomeArePublished()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Inspections", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        // Only the work itself matters here, so the rows that it refers to are left out.
        await ExecuteAsync(connection,
            """
            SET session_replication_role = replica;
            INSERT INTO org.work_orders (tenant_id, id, year, sequence, is_request, status, postponed_until, facility_id,
                work_type_id, priority, title, description, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 2026, 1, false, 'Postponed', '2099-01-01Z', gen_random_uuid(),
                gen_random_uuid(), 'Low', 'T', 'D', gen_random_uuid(), now(), 1)
            """);
        var before = await DescribeAsync(connection);
        const string Present = "SELECT to_jsonb(w) - 'field_rule_version_id' FROM org.work_orders w";
        var work = await ReadAsync(connection, Present);

        await context.Database.MigrateAsync("FieldRules", Token);
        var after = await DescribeAsync(connection);
        Assert.Equal(1L, await ReadAsync(
            connection, "SELECT count(*) FROM org.work_orders WHERE field_rule_version_id IS NULL"));
        Assert.Contains("proteofm_api UPDATE org work_orders field_rule_version_id", after);
        Assert.DoesNotContain("proteofm_worker UPDATE org work_orders field_rule_version_id", after);
        await ExecuteAsync(connection,
            """
            INSERT INTO org.field_rule_versions (tenant_id, id, work_type_id, number, definition, published_at, published_by)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, '[]', now(), gen_random_uuid())
            """);

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("Inspections", Token));

        Assert.Contains("published field rules", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(after, await DescribeAsync(connection));
        await ExecuteAsync(connection, "DELETE FROM org.field_rule_versions");
        await context.Database.MigrateAsync("Inspections", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(work, await ReadAsync(connection, Present));

        await context.Database.MigrateAsync("FieldRules", Token);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public async Task PresentNotificationsStayWhenFindingsComeAndGo()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Inspections", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        // Only the notification matters here, so the work that it names is left out.
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.notifications (tenant_id, id, user_id, work_order_id, kind, event_key, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Assigned', 'E', now())
            """);
        const string Present = "SELECT count(*) FROM org.notifications WHERE work_order_id IS NOT NULL";
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync("Findings", Token);
        var after = await DescribeAsync(connection);
        Assert.Contains("proteofm_worker UPDATE org findings notices_sent", after);
        Assert.DoesNotContain("proteofm_worker UPDATE org findings state", after);
        Assert.Equal(1L, await ReadAsync(connection, Present));
        await context.Database.MigrateAsync("Inspections", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, Present));

        await context.Database.MigrateAsync("Findings", Token);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public async Task TheWayBackStopsWhileSomethingNeedsFindings()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Findings", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddFinding =
            """
            INSERT INTO org.findings (tenant_id, id, facility_id, is_critical_question, title, severity, state,
                notices_sent, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), false, 'F', 'Low', 'Open', 0,
                gen_random_uuid(), now(), 1)
            """;
        const string AddRule =
            """
            INSERT INTO org.finding_rules (tenant_id, automatic_work, changed_by, changed_at, version)
            VALUES (gen_random_uuid(), 'Never', gen_random_uuid(), now(), 1)
            """;
        const string AddDependency =
            """
            INSERT INTO org.work_order_dependencies (tenant_id, work_order_id, main_work_order_id, facility_id,
                is_required, diagnosis, reason, created_by, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), true, 'D', 'R',
                gen_random_uuid(), now())
            """;
        const string AddDocument =
            """
            INSERT INTO org.compliance_documents (tenant_id, id, inspection_id, number, snapshot, form_ids,
                finding_ids, approved_by, approved_at, requested_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, '{}', '{}', '{}', gen_random_uuid(),
                now(), now())
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.compliance_documents", AddDocument, "records of approvals"),
            ("org.findings", AddFinding, "findings or a rule"),
            ("org.finding_rules", AddRule, "findings or a rule"),
            ("org.work_order_dependencies", AddDependency, "work that belongs to other work"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("Inspections", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Inspections", Token);
    }

    [Fact]
    public async Task PresentNotificationsStayWhenCleaningComesAndGoes()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Findings", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        // Only the notification matters here, so the work that it names is left out.
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.notifications (tenant_id, id, user_id, work_order_id, kind, event_key, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Assigned', 'E', now())
            """);
        const string Present = "SELECT count(*) FROM org.notifications WHERE work_order_id IS NOT NULL";
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync("Cleaning", Token);
        var after = await DescribeAsync(connection);
        Assert.Contains("proteofm_worker UPDATE org cleaning_rounds notice_at", after);
        Assert.DoesNotContain("proteofm_worker UPDATE org cleaning_rounds shift", after);
        Assert.Equal(1L, await ReadAsync(connection, Present));
        await context.Database.MigrateAsync("Findings", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, Present));

        await context.Database.MigrateAsync("Cleaning", Token);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public async Task TheWayBackStopsWhileThereAreProgramsOfCleaning()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Cleaning", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var after = await DescribeAsync(connection);
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.cleaning_programs (tenant_id, program_id, facility_id, zone_id, shift, products, equipment)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'S', '{}', '{}')
            """);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync("Findings", Token));

        Assert.Contains("programs of cleaning", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(after, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.cleaning_programs"));
    }

    [Fact]
    public async Task TheWayBackStopsWhileThereAreMessages()
    {
        const string Count = "SELECT count(*) FROM org.messages";
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("RegionalPlanning", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        await context.Database.MigrateAsync("Messages", Token);
        var after = await DescribeAsync(connection);
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.messages (tenant_id, id, conversation_id, sequence, author_id, text, mentioned_ids, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, gen_random_uuid(), 'M', '{}', now())
            """);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync("RegionalPlanning", Token));

        Assert.Contains("There are messages", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(after, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, Count));

        await ExecuteAsync(connection, "DELETE FROM org.messages");
        await context.Database.MigrateAsync("RegionalPlanning", Token);
        Assert.Equal(before, await DescribeAsync(connection));
    }

    [Fact]
    public async Task TheWayBackStopsWhileThereAreRequestsForSupport()
    {
        const string Count = "SELECT count(*) FROM org.work_support_requests";
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Messages", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        await context.Database.MigrateAsync("SupportRequests", Token);
        var after = await DescribeAsync(connection);
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.work_support_requests (tenant_id, id, work_order_id, kind, membership_id, attempted, need, state,
                created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Support', gen_random_uuid(), 'A', 'N',
                'Waiting', now())
            """);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync("Messages", Token));

        Assert.Contains("There are requests for support", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(after, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, Count));

        await ExecuteAsync(connection, "DELETE FROM org.work_support_requests");
        await context.Database.MigrateAsync("Messages", Token);
        Assert.Equal(before, await DescribeAsync(connection));
    }

    [Fact]
    public async Task ExceededLimitsFromBeforeStayWithoutAFindingAndTheWayBackStopsWhileOneHasIt()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Cleaning", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        // Only the row matters here, so the work and the measurement that it names are left out.
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), now())
            """);
        const string Rows = "SELECT count(*) FROM org.threshold_follow_ups";
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync("ThresholdFindings", Token);
        var after = await DescribeAsync(connection);
        Assert.Equal(1L, await ReadAsync(connection, $"{Rows} WHERE finding_id IS NULL AND facility_id IS NULL"));
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, finding_id,
                facility_id, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(),
                gen_random_uuid(), gen_random_uuid(), now())
            """);
        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("Cleaning", Token));
        Assert.Contains("findings from measurements", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal(after, await DescribeAsync(connection));
        Assert.Equal(2L, await ReadAsync(connection, Rows));

        await ExecuteAsync(connection, "DELETE FROM org.threshold_follow_ups WHERE finding_id IS NOT NULL");
        await context.Database.MigrateAsync("Cleaning", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, Rows));

        await context.Database.MigrateAsync("ThresholdFindings", Token);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public Task TheControlsMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("FieldService", "Controls");

    [Fact]
    public async Task TheWayBackStopsWhileSomethingNeedsControls()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Controls", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddPlan =
            """
            INSERT INTO org.control_plans (tenant_id, id, asset_id, title, type, outside_body, unit, every, next_due_on,
                reminder_days, is_active, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'C', 'Other', 'O', 'Month', 1, '2099-02-01', 1,
                false, gen_random_uuid(), now(), 1)
            """;
        const string AddCertificate =
            """
            INSERT INTO org.certificates (tenant_id, id, asset_id, name, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'C', gen_random_uuid(), now(), 1)
            """;
        const string AddCalibration =
            """
            INSERT INTO org.calibrations (tenant_id, id, asset_id, name, reference_value, tolerance, measured_value, unit,
                is_within_tolerance, measured_at, created_by, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'C', 10, 1, 10, 'bar', true, now(),
                gen_random_uuid(), now())
            """;
        const string AddLastControl =
            """
            INSERT INTO org.last_controls (tenant_id, id, facility_id, work_order_id, procedure_version_id, finished_at,
                created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), now(),
                now(), 1)
            """;
        const string AddDraft =
            """
            INSERT INTO org.procedures (tenant_id, id, code, title, description, draft, is_active, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'P', 'P', '',
                '{"sections": [], "lastControlProcedureId": "00000001-0000-0000-0000-000000000001"}', true, now(), 1)
            """;
        const string AddVersion =
            """
            INSERT INTO org.procedure_versions (tenant_id, id, procedure_id, number, title, description, definition, published_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 'P', '',
                '{"sections": [], "lastControlProcedureId": "00000001-0000-0000-0000-000000000001"}', now())
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.control_plans", AddPlan, "control plans"),
            ("org.certificates", AddCertificate, "certificates"),
            ("org.calibrations", AddCalibration, "calibrations"),
            ("org.last_controls", AddLastControl, "last controls"),
            ("org.procedures", AddDraft, "ask for a last control"),
            ("org.procedure_versions", AddVersion, "ask for a last control"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("FieldService", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("FieldService", Token);
    }

    [Fact]
    public async Task TheWayBackStopsWhileThereIsAMeasurementOrASentReading()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Measurements", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddMeasurement =
            """
            INSERT INTO org.measurement_definitions (tenant_id, meter_id, kind, decimals, reviews_invalid_device)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'Voltage', 1, true)
            """;
        const string AddReading =
            """
            INSERT INTO org.meter_readings (tenant_id, id, meter_id, kind, epoch, value, observed_at, recorded_at,
                recorded_by, origin, external_id)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Reading', 0, 1, now(), now(),
                gen_random_uuid(), 'plant', '1')
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.measurement_definitions", AddMeasurement, "There are measurements"),
            ("org.meter_readings", AddReading, "readings of another system"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync("Controls", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Controls", Token);
    }

    [Fact]
    public async Task TheWayBackStopsWhileABatchIsHeldOrAResultIsShared()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Results", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddLink =
            """
            INSERT INTO org.result_links (tenant_id, id, facility_id, inspection_id, recipient_name, recipient_email, code_hash,
                created_by, created_at, expires_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'N', 'n@example.test',
                sha256('N'), gen_random_uuid(), now(), now() + interval '1 day', 1)
            """;
        const string AddHold =
            """
            INSERT INTO org.quality_holds (tenant_id, id, facility_id, inspection_id, opened_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), now())
            """;
        const string AddRule =
            """
            INSERT INTO org.hold_rules (tenant_id, procedure_id, trigger, batch_field_id, isolation_title, changed_by, changed_at,
                version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'EveryFailure', gen_random_uuid(), 'I', gen_random_uuid(), now(), 1)
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.result_links", AddLink, "There are links to results"),
            ("org.quality_holds", AddHold, "There are held batches"),
            ("org.hold_rules", AddRule, "There are rules that hold batches"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("Measurements", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Measurements", Token);
    }

    [Fact]
    public Task ThePartsMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Operations", "Parts");

    [Fact]
    public async Task TheWayBackStopsWhileSomethingNeedsParts()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Parts", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddPart =
            """
            INSERT INTO org.parts (id, tenant_id, sku, normalized_sku, name, unit, properties, is_active, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'P', 'P', 'P', 'Piece', '[]', false, now(), 1)
            """;
        const string AddStore =
            """
            INSERT INTO org.warehouses (id, tenant_id, facility_id, code, name, is_active, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'S', 'S', false, now(), 1)
            """;
        const string AddKeeper =
            """
            INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'StoreKeeper', now())
            """;
        const string AddInvitation =
            """
            INSERT INTO identity.invitation_grants (id, tenant_id, invitation_id, facility_id, role)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'StoreKeeper')
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.parts", AddPart, "parts or stores"),
            ("org.warehouses", AddStore, "parts or stores"),
            ("identity.role_assignments", AddKeeper, "store keepers"),
            ("identity.invitation_grants", AddInvitation, "store keepers"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync("Operations", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Operations", Token);
    }

    [Fact]
    public async Task TheRegionalPlanningMigrationTakesItsNotificationsAwayAndRunsAgain()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Parts", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        var before = await DescribeAsync(connection);
        await context.Database.MigrateAsync("RegionalPlanning", Token);
        var after = await DescribeAsync(connection);
        // Only the kinds matter here, so the work and the leave that they name are left out.
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.notifications (tenant_id, id, user_id, work_order_id, leave_request_id, kind, event_key,
                created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), NULL, 'Assigned', 'E',
                now()),
                (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), NULL, gen_random_uuid(), 'LeaveRequested', 'L',
                now())
            """);

        await context.Database.MigrateAsync("Parts", Token);

        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.notifications WHERE kind = 'Assigned'"));
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.notifications"));
        await ExecuteAsync(connection, "DELETE FROM org.notifications");
        await context.Database.MigrateAsync("RegionalPlanning", Token);
        Assert.NotEqual(before, after);
        Assert.Equal(after, await DescribeAsync(connection));
    }

    [Fact]
    public Task TheVendorsMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("SupportRequests", "Vendors");

    [Fact]
    public async Task TheWayBackStopsWhileSomethingNeedsVendors()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Vendors", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddVendor =
            """
            INSERT INTO org.vendors (id, tenant_id, kind, name, is_active, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'Service', 'V', false, now(), 1)
            """;
        const string AddMember =
            """
            INSERT INTO identity.memberships (id, tenant_id, user_id, is_active, is_emergency_admin, created_at, version, vendor_id)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), false, false, now(), 1, gen_random_uuid())
            """;
        const string AddPurchaser =
            """
            INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Purchaser', now())
            """;
        const string AddInvitation =
            """
            INSERT INTO identity.invitation_grants (id, tenant_id, invitation_id, facility_id, role)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Purchaser')
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.vendors", AddVendor, "There are vendors"),
            ("identity.memberships", AddMember, "people of vendors"),
            ("identity.role_assignments", AddPurchaser, "purchasers"),
            ("identity.invitation_grants", AddInvitation, "purchasers"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync("SupportRequests", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("SupportRequests", Token);
    }

    [Fact]
    public Task ThePurchasesMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Vendors", "Purchases");

    [Fact]
    public async Task TheWayBackStopsWhileThereArePurchases()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Purchases", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddOrder =
            """
            INSERT INTO org.purchase_orders (tenant_id, id, facility_id, warehouse_id, vendor_id, year, sequence, state,
                current_version, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 2026, 1,
                'Draft', 1, gen_random_uuid(), now(), 1)
            """;
        const string AddRequest =
            """
            INSERT INTO org.purchase_requests (tenant_id, id, facility_id, part_id, quantity, state, created_by, created_at,
                version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 'Open', gen_random_uuid(),
                now(), 1)
            """;
        const string AddImport =
            """
            INSERT INTO org.import_batches (tenant_id, id, facility_id, created_by_membership_id, kind, file_hash, mapping_hash,
                source_hash, status, row_count, valid_count, invalid_count, skipped_count, error_count, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Offers', sha256('F'), sha256('M'), sha256('S'),
                'Ready', 1, 1, 0, 0, 0, now(), 1)
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.purchase_orders", AddOrder, "There are purchases"),
            ("org.purchase_requests", AddRequest, "There are purchases"),
            ("org.import_batches", AddImport, "imported catalogues"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(() => context.Database.MigrateAsync("Vendors", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Vendors", Token);
    }

    [Fact]
    public Task TheCostsMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Purchases", "Costs");

    [Fact]
    public async Task TheWayBackStopsWhileThereAreCostsOrHistoryOfAssets()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Costs", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddCost =
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, kind, cost_on, amount, currency, description, entered_by,
                created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Other', '2026-01-01', 1, 'EUR', 'D',
                gen_random_uuid(), now())
            """;
        const string AddRate =
            """
            INSERT INTO org.cost_rates (tenant_id, id, facility_id, hourly_rate, currency, starts_on, created_by, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 'EUR', '2026-01-01', gen_random_uuid(), now())
            """;
        const string AddBudget =
            """
            INSERT INTO org.budgets (tenant_id, id, facility_id, department_id, starts_on, ends_on, currency, created_by,
                created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), '2026-01-01', '2026-12-31',
                'EUR', gen_random_uuid(), now(), 1)
            """;
        const string AddEvent =
            """
            INSERT INTO org.asset_events (tenant_id, id, asset_id, facility_id, kind, occurred_on, recorded_by, recorded_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Purchase', '2026-01-01',
                gen_random_uuid(), now())
            """;
        const string AddTransfer =
            """
            INSERT INTO org.asset_transfers (tenant_id, id, asset_id, from_facility_id, to_facility_id, status, reason,
                requested_by, requested_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Requested',
                'R', gen_random_uuid(), now(), 1)
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.cost_entries", AddCost, "There are costs"),
            ("org.cost_rates", AddRate, "There are costs"),
            ("org.budgets", AddBudget, "There are costs"),
            ("org.asset_events", AddEvent, "There is history of assets"),
            ("org.asset_transfers", AddTransfer, "There is history of assets"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("Purchases", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Purchases", Token);
    }

    [Fact]
    public Task TheWorkflowsMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Costs", "Workflows");

    [Fact]
    public Task TheTranslationsMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Workflows", "Translations");

    [Fact]
    public Task TheSecurityMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Translations", "Security");

    [Fact]
    public Task TheWorkPermitMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Security", "WorkPermits");

    [Fact]
    public Task TheEnvironmentMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("WorkPermits", "EnvironmentDuties");

    [Fact]
    public Task TheLiveLocationMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("EnvironmentDuties", "LiveLocation");

    [Fact]
    public async Task TheWayBackStopsWhileSomebodyHasSharedPositions()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("LiveLocation", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(connection,
            """
            INSERT INTO org.sharing_sessions (tenant_id, id, membership_id, facility_id, shift_id, shift_on, ends_at,
                sign_in_id, policy_number, consented_at, started_at, active_since, ended_at, end_reason, keep_until)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(),
                '2099-01-01', '2099-01-01 16:00Z', gen_random_uuid(), 1, '2099-01-01 08:00Z', '2099-01-01 08:00Z',
                '2099-01-01 08:00Z', '2099-01-01 09:00Z', 'Stopped', '2199-01-01Z')
            """);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("EnvironmentDuties", Token));

        Assert.StartsWith("There are shared positions", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        await ExecuteAsync(connection, "TRUNCATE org.sharing_sessions CASCADE");
        await context.Database.MigrateAsync("EnvironmentDuties", Token);
    }

    [Fact]
    public Task TheWorkMaterialsMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("LiveLocation", "WorkMaterials");

    [Fact]
    public async Task TheWayBackStopsWhileThereAreMaterialsSerialsOrConfirmations()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("WorkMaterials", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddTemplatePart =
            """
            INSERT INTO org.work_order_template_parts (tenant_id, template_id, part_id, quantity, spare_quantity, needs_serial)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 0, false)
            """;
        const string AddMaterial =
            """
            INSERT INTO org.work_materials (tenant_id, work_order_id, requires_parts)
            VALUES (gen_random_uuid(), gen_random_uuid(), true)
            """;
        const string AddNeed =
            """
            INSERT INTO org.part_needs (tenant_id, work_order_id, part_id, quantity, spare_quantity, changed_by, changed_at,
                version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 1, gen_random_uuid(), now(), 1)
            """;
        const string AddSerial =
            """
            INSERT INTO org.serial_uses (tenant_id, id, facility_id, part_id, serial, issue_id)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'S', gen_random_uuid())
            """;
        const string AddFinding =
            """
            INSERT INTO org.findings (tenant_id, id, facility_id, is_critical_question, title, severity, state, notices_sent,
                needs_service, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), false, 'F', 'Low', 'Open', 0, true,
                gen_random_uuid(), now(), 1)
            """;
        const string AddHours =
            """
            INSERT INTO org.cost_entries (tenant_id, id, facility_id, work_order_id, kind, cost_on, amount, currency, minutes,
                unit_price, vendor_id, vendor_job_id, description, entered_by, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'OutsideService', '2026-01-01',
                1, 'EUR', 60, 1, gen_random_uuid(), gen_random_uuid(), 'D', gen_random_uuid(), now())
            """;
        const string AddReview =
            """
            INSERT INTO org.inspection_reviews (tenant_id, inspection_id, field_id, reviewed_by, video_id, reviewed_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), now())
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.work_order_template_parts", AddTemplatePart, "There are materials of work"),
            ("org.work_materials", AddMaterial, "There are materials of work"),
            ("org.part_needs", AddNeed, "There are materials of work"),
            ("org.serial_uses", AddSerial, "There are serial numbers"),
            ("org.findings", AddFinding, "There are serial numbers"),
            ("org.cost_entries", AddHours, "costs of outside hours"),
            ("org.inspection_reviews", AddReview, "There are steps that ask for a confirmation"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("LiveLocation", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("LiveLocation", Token);
    }

    [Fact]
    public Task TheDashboardMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("WorkMaterials", "Dashboards");

    [Theory]
    [InlineData("org.dashboards",
        """
        INSERT INTO org.dashboards (tenant_id, id, user_id, name, cards, created_at, version)
        VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'D', '[]', now(), 1)
        """)]
    [InlineData("org.report_schedules",
        """
        INSERT INTO org.report_schedules (tenant_id, id, user_id, facility_id, name, report_id, filter, format, frequency,
            minute, recipient_ids, valid_until, state, next_run_at, created_at, version)
        VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'R', 'R01', '{}', 'Csv', 'Daily',
            480, ARRAY[gen_random_uuid()], '2099-01-01', 'Active', now(), now(), 1)
        """)]
    public async Task TheWayBackStopsWhileThereAreDashboardsOrPlannedReports(string table, string add)
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Dashboards", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(connection, add);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("WorkMaterials", Token));

        Assert.StartsWith("There are dashboards or planned reports", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
        await ExecuteAsync(connection, $"DELETE FROM {table}");
        await context.Database.MigrateAsync("WorkMaterials", Token);
    }

    [Fact]
    public Task TheBudgetsMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Dashboards", "Budgets");

    [Fact]
    public async Task TheWayBackStopsWhileThereAreBudgetsOrSourcesOfStock()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Budgets", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddBudget =
            """
            INSERT INTO org.annual_budgets (tenant_id, id, year, currency, created_by, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 2027, 'EUR', gen_random_uuid(), now(), 1)
            """;
        const string AddVersion =
            """
            INSERT INTO org.annual_budget_versions (tenant_id, budget_id, number, state, created_by, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), 1, 'Draft', gen_random_uuid(), now())
            """;
        const string AddLine =
            """
            INSERT INTO org.annual_budget_lines (tenant_id, budget_id, version_number, facility_id, kind, month, amount)
            VALUES (gen_random_uuid(), gen_random_uuid(), 1, gen_random_uuid(), 'Part', 1, 1)
            """;
        const string AddSource =
            """
            INSERT INTO org.stock_sources (tenant_id, id, part_id, name, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'S', now(), 1)
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("org.annual_budgets", AddBudget, "There are budgets of a year"),
            ("org.annual_budget_versions", AddVersion, "There are budgets of a year"),
            ("org.annual_budget_lines", AddLine, "There are budgets of a year"),
            ("org.stock_sources", AddSource, "There is stock that another system keeps"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("Dashboards", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Dashboards", Token);
    }

    [Fact]
    public async Task TheInterventionsMigrationGivesPresentOrganizationsThirtyDaysAndRunsAgain()
    {
        const string Days = "SELECT repeat_days FROM platform.tenants WHERE slug = 'a'";
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Budgets", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection,
            """
            INSERT INTO platform.tenants (id, slug, name, default_locale, time_zone, created_at, version)
            VALUES (gen_random_uuid(), 'a', 'A', 'en', 'UTC', now(), 1)
            """);
        var before = await DescribeAsync(connection);

        await context.Database.MigrateAsync("Interventions", Token);
        var after = await DescribeAsync(connection);
        Assert.Equal(30, await ReadAsync(connection, Days));
        foreach (var days in new[] { 0, 366 })
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => ExecuteAsync(connection, $"UPDATE platform.tenants SET repeat_days = {days}"));
            Assert.Equal("ck_tenants_repeat_days", refused.ConstraintName);
        }

        await context.Database.MigrateAsync("Budgets", Token);
        Assert.Equal(before, await DescribeAsync(connection));
        await context.Database.MigrateAsync("Interventions", Token);

        Assert.NotEqual(before, after);
        Assert.Equal(after, await DescribeAsync(connection));
        Assert.Equal(30, await ReadAsync(connection, Days));
    }

    [Fact]
    public Task TheIntegrationMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Interventions", "Integrations");

    [Fact]
    public Task TheReportLanguageMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Integrations", "ReportLanguage");

    /// <summary>A plan that was there before has no language, so its recipients keep their own.</summary>
    [Fact]
    public async Task APlannedReportFromBeforeKeepsTheLanguageOfItsRecipients()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Integrations", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.report_schedules (tenant_id, id, user_id, facility_id, name, report_id, filter, format, frequency,
                minute, recipient_ids, valid_until, state, next_run_at, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'R', 'R01', '{}', 'Csv', 'Daily',
                480, ARRAY[gen_random_uuid()], '2099-01-01', 'Active', now(), now(), 1)
            """);

        await context.Database.MigrateAsync("ReportLanguage", Token);

        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.report_schedules WHERE language IS NULL"));
    }

    [Fact]
    public async Task TheWayBackStopsWhileThereAreConnections()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Integrations", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.connectors (tenant_id, id, name, source_system, key_hash, scopes, facility_ids, created_by,
                created_at, valid_until, webhook_events, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'C', 'erp', decode('00', 'hex'), ARRAY['SendOrders'],
                ARRAY[gen_random_uuid()], gen_random_uuid(), now(), now() + interval '1 day', ARRAY[]::text[], 1)
            """);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("Interventions", Token));

        Assert.StartsWith("There are connections of outside systems", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.connectors"));
        await ExecuteAsync(connection, "DELETE FROM org.connectors");
        await context.Database.MigrateAsync("Interventions", Token);
    }

    [Fact]
    public Task TheSensorMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("ReportLanguage", "Sensors");

    [Fact]
    public async Task TheWayBackStopsWhileThereAreChannels()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Sensors", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.channels (tenant_id, id, meter_id, name, quantity, unit, source, is_submeter, is_active, version,
                created_by, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'C', 'Energy', 'kWh', 'Manual', false, true, 1,
                gen_random_uuid(), now())
            """);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("ReportLanguage", Token));

        Assert.StartsWith("There are channels of sensors", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.channels"));
        await ExecuteAsync(connection, "DELETE FROM org.channels");
        await context.Database.MigrateAsync("ReportLanguage", Token);
    }

    [Fact]
    public Task TheMachineMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Sensors", "MachineEvents");

    [Fact]
    public async Task TheWayBackStopsWhileThereAreCodesOrMachines()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("MachineEvents", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        (string Table, string Add)[] cases =
        [
            ("org.machine_codes",
                """
                INSERT INTO org.machine_codes (tenant_id, id, source_system, code, is_downtime, created_at, version)
                VALUES (gen_random_uuid(), gen_random_uuid(), 'plc', 'E', false, now(), 1)
                """),
            ("org.machine_devices",
                """
                INSERT INTO org.machine_devices (tenant_id, id, source_system, key, asset_id, is_active, created_by,
                    created_at, version)
                VALUES (gen_random_uuid(), gen_random_uuid(), 'plc', 'K', gen_random_uuid(), true, gen_random_uuid(), now(), 1)
                """),
        ];
        foreach (var (table, add) in cases)
        {
            await ExecuteAsync(connection, add);

            var refusal = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("Sensors", Token));

            Assert.StartsWith("There are codes or machines", refusal.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Sensors", Token);
    }

    [Fact]
    public Task TheSuggestionMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("MachineEvents", "Suggestions");

    [Fact]
    public Task TheInsightMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("LedgerAndPeople", "Insights");

    [Theory]
    [InlineData(
        "org.transcripts",
        "INSERT INTO org.transcripts (tenant_id, id, language, state, created_by, created_at, version) "
        + "VALUES (gen_random_uuid(), gen_random_uuid(), 'en', 'Off', gen_random_uuid(), now(), 1)")]
    [InlineData(
        "org.suggestions",
        "INSERT INTO org.suggestions (tenant_id, id, facility_id, kind, source_text, source_version, language, state, draft, "
        + "fields, is_asset_decided, offered_grounds, cited_grounds, created_by, created_at, version) VALUES "
        + "(gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'Text', 'T', 1, 'en', 'Open', 'Off', '[]', false, "
        + "ARRAY[]::uuid[], ARRAY[]::uuid[], gen_random_uuid(), now(), 1)")]
    public async Task TheWayBackStopsWhileThereAreRecordingsOrSuggestions(string table, string insert)
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Suggestions", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(connection, insert);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("MachineEvents", Token));

        Assert.StartsWith("There are recordings or suggestions", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
        await ExecuteAsync(connection, $"DELETE FROM {table}");
        await context.Database.MigrateAsync("MachineEvents", Token);
    }

    [Fact]
    public Task TheLedgerMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Suggestions", "LedgerAndPeople");

    [Theory]
    [InlineData(
        "ledger_lines",
        """
        INSERT INTO org.ledger_lines (tenant_id, id, facility_id, cost_entry_id, connector_id, quantity, unit, state, attempts,
            sent_by, created_at, version)
        VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 'Service',
            'Waiting', 0, gen_random_uuid(), now(), 1)
        """,
        "There are costs in an outside ledger")]
    [InlineData(
        "outside_people",
        """
        INSERT INTO org.outside_people (tenant_id, id, source_system, outside_id, membership_id, created_by, created_at)
        VALUES (gen_random_uuid(), gen_random_uuid(), 'people', 'P', gen_random_uuid(), gen_random_uuid(), now())
        """,
        "There are people from an outside system")]
    [InlineData(
        "inbox_events",
        """
        INSERT INTO org.inbox_events (tenant_id, id, connector_id, source_system, kind, external_key, external_version,
            facility_id, payload, content_hash, state, attempts, error_fields, received_at, version)
        VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'people', 'Certificate', 'C', 1, gen_random_uuid(),
            '{}', decode('00', 'hex'), 'Failed', 1, ARRAY[]::text[], now(), 1)
        """,
        "There are entries about people in the inbox")]
    [InlineData(
        "connectors",
        """
        INSERT INTO org.connectors (tenant_id, id, name, source_system, key_hash, scopes, facility_ids, created_by, created_at,
            valid_until, webhook_events, version)
        VALUES (gen_random_uuid(), gen_random_uuid(), 'C', 'people', decode('00', 'hex'), ARRAY['ReadDatasets', 'SendPeople'],
            ARRAY[gen_random_uuid()], gen_random_uuid(), now(), now() + interval '1 day', ARRAY[]::text[], 1)
        """,
        "There are connections for costs or people")]
    public async Task TheWayBackStopsWhileThereAreCostsInALedgerOrPeopleFromOutside(string table, string row, string reason)
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("LedgerAndPeople", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(connection, row);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("Suggestions", Token));

        Assert.StartsWith(reason, refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM org.{table}"));
        await ExecuteAsync(connection, $"DELETE FROM org.{table}");
        await context.Database.MigrateAsync("Suggestions", Token);
        // The version before keeps every entry, and its tables are still bound to the organization for everybody.
        Assert.Equal(false, await ReadAsync(
            connection, "SELECT has_table_privilege('proteofm_api', 'org.inbox_events', 'DELETE')"));
        Assert.Equal(2L, await ReadAsync(
            connection,
            "SELECT count(*) FROM pg_class WHERE relforcerowsecurity "
            + "AND oid IN ('org.inbox_events'::regclass, 'org.connectors'::regclass)"));
    }

    [Fact]
    public async Task TheWayBackStopsWhileThereAreExplanations()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Insights", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            "INSERT INTO org.analysis_runs (tenant_id, id, kind, report, language, read_at, source_ids, work_ids, procedure_ids, "
            + "is_origin_known, digest, facts, unanswered, state, prompt_version, explanations, decision, "
            + "created_by, created_at, version) VALUES (gen_random_uuid(), gen_random_uuid(), 'Report', '{}', 'en', now(), ARRAY[]::uuid[], ARRAY[]::uuid[], "
            + "ARRAY[]::uuid[], true, '\\x00', '[]', '[]', 'Off', 1, '[]', 'Open', gen_random_uuid(), now(), 1)");
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("LedgerAndPeople", Token));

        Assert.StartsWith("There are explanations", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.analysis_runs"));
        await ExecuteAsync(connection, "DELETE FROM org.analysis_runs");
        await context.Database.MigrateAsync("LedgerAndPeople", Token);
    }

    [Fact]
    public Task TheReliabilityMigrationLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Insights", "Reliability");

    [Theory]
    [InlineData(
        "org.interval_proposals",
        "INSERT INTO org.interval_proposals (tenant_id, id, plan_id, plan_version, method, method_version, confidence, reason, "
        + "present_unit, present_every, proposed_unit, proposed_every, from_at, until_at, failures, present_work_minutes, "
        + "proposed_work_minutes, present_downtime_minutes, proposed_downtime_minutes, planned_work_ids, repair_ids, "
        + "created_by, created_at, state, version) VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 1, 'm', 1, 'Low', 'SmallSample', 'Day', "
        + "60, 'Day', 30, now(), now(), 3, 1, 2, 2, 1, '{}', '{}', gen_random_uuid(), now(), 'Open', 1)")]
    [InlineData(
        "org.failure_analyses",
        "INSERT INTO org.failure_analyses (tenant_id, id, asset_id, failure_mode_id, effect, cause, severity, occurrence, "
        + "detection, is_active, created_by, created_at, version) VALUES (gen_random_uuid(), gen_random_uuid(), "
        + "gen_random_uuid(), gen_random_uuid(), 'E', 'C', 1, 1, 1, true, gen_random_uuid(), now(), 1)")]
    [InlineData(
        "org.production_records",
        "INSERT INTO org.production_records (tenant_id, id, asset_id, started_at, ended_at, unit, recorded_by, recorded_at, "
        + "version) VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), now() - interval '1 hour', now(), "
        + "'piece', gen_random_uuid(), now(), 1)")]
    public async Task TheWayBackStopsWhileThereAreDecisionsOrEnteredValues(string table, string insert)
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Reliability", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(connection, insert);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("Insights", Token));

        Assert.StartsWith("There are proposals, analyses", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
        await ExecuteAsync(connection, $"DELETE FROM {table}");
        await context.Database.MigrateAsync("Insights", Token);
    }

    [Fact]
    public Task TheManualMigrationLeavesNothingBehindAndRunsAgain() => GoForthAndBackAsync("Reliability", "Manuals");

    [Fact]
    public async Task TheWayBackStopsWhileThereAreManuals()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Manuals", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(
            connection,
            """
            INSERT INTO org.manuals (tenant_id, id, series_id, title, manufacturer, model, edition, starts_on, created_by,
                created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'T', 'M', 'X', '1', '2026-01-01',
                gen_random_uuid(), now(), 1)
            """);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("Reliability", Token));

        Assert.StartsWith("There are manuals", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, "SELECT count(*) FROM org.manuals"));
        await ExecuteAsync(connection, "DELETE FROM org.manuals");
        await context.Database.MigrateAsync("Reliability", Token);
    }

    [Fact]
    public Task TheMigrationOfThePilotLeavesNothingBehindAndRunsAgain() =>
        GoForthAndBackAsync("Manuals", "ConditionPilot");

    [Theory]
    [InlineData(
        "org.condition_pilots",
        "INSERT INTO org.condition_pilots (tenant_id, id, channel_id, from_day, to_day, method, method_version, unit, inputs, "
        + "input_hash, result, work_ids, is_without_repairs, created_by, created_at) VALUES (gen_random_uuid(), "
        + "gen_random_uuid(), gen_random_uuid(), '2026-01-01', '2026-03-31', 'm', 1, 'h', '{}', sha256('x'), '{}', '{}', "
        + "false, gen_random_uuid(), now())")]
    [InlineData(
        "org.channels",
        "INSERT INTO org.channels (tenant_id, id, meter_id, name, quantity, unit, source, source_system, key, "
        + "expected_seconds, is_submeter, is_active, version, created_by, created_at, removed_at, removed_by, removal_reason) "
        + "VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), 'C', 'Duration', 'h', 'Gateway', 'gateway', 'K', "
        + "900, false, false, 1, gen_random_uuid(), now(), now(), gen_random_uuid(), 'R')")]
    public async Task TheWayBackStopsWhileThereAreRunsOrSensorsThatLeft(string table, string insert)
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("ConditionPilot", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        await ExecuteAsync(connection, insert);
        var before = await DescribeAsync(connection);

        var refusal = await Assert.ThrowsAsync<PostgresException>(
            () => context.Database.MigrateAsync("Reliability", Token));

        Assert.StartsWith("There are runs of the comparison", refusal.MessageText, StringComparison.Ordinal);
        Assert.Equal(before, await DescribeAsync(connection));
        Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
        await ExecuteAsync(connection, $"DELETE FROM {table}");
        await context.Database.MigrateAsync("Reliability", Token);
    }

    [Fact]
    public async Task TheWayBackStopsWhileSomebodyHasAnOwnRoleOrARuleIsInForce()
    {
        var (owner, superuser) = await database.CreateDatabaseAsync();
        await using var context = new ProteoDbContext(ProteoDbContextFactory.CreateOptions(owner), new TenantContext());
        await context.Database.MigrateAsync("Workflows", Token);
        await using var connection = await DatabaseFixture.OpenAsync(superuser);
        await ExecuteAsync(connection, "SET session_replication_role = replica");
        var before = await DescribeAsync(connection);
        const string AddOwnRole =
            """
            INSERT INTO identity.role_profile_grants (tenant_id, id, membership_id, profile_id, created_at)
            VALUES (gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), gen_random_uuid(), now())
            """;
        const string AddRule =
            """
            INSERT INTO org.automation_rules (tenant_id, id, name, definition, published_number, is_active, created_at, version)
            VALUES (gen_random_uuid(), gen_random_uuid(), 'R', '{}', 1, true, now(), 1)
            """;
        (string Table, string Add, string Reason)[] cases =
        [
            ("identity.role_profile_grants", AddOwnRole, "There are people with an own role"),
            ("org.automation_rules", AddRule, "There are rules in force"),
        ];
        foreach (var (table, add, reason) in cases)
        {
            await ExecuteAsync(connection, add);

            var refused = await Assert.ThrowsAsync<PostgresException>(
                () => context.Database.MigrateAsync("Costs", Token));

            Assert.Contains(reason, refused.MessageText, StringComparison.Ordinal);
            Assert.Equal(before, await DescribeAsync(connection));
            Assert.Equal(1L, await ReadAsync(connection, $"SELECT count(*) FROM {table}"));
            await ExecuteAsync(connection, $"DELETE FROM {table}");
        }

        await context.Database.MigrateAsync("Costs", Token);
    }

    /// <summary>The policies, triggers, functions, views, rights on columns, constraints and indexes of the database.</summary>
    private static async Task<List<string>> DescribeAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT rule COLLATE "C" FROM (
                SELECT concat_ws(' ', 'policy', schemaname, tablename, policyname, permissive, roles::text, cmd,
                    'using', qual, 'check', with_check) AS rule FROM pg_policies
                UNION ALL SELECT pg_get_triggerdef(oid) FROM pg_trigger WHERE NOT tgisinternal
                UNION ALL SELECT pg_get_functiondef(oid) FROM pg_proc
                    WHERE prokind = 'f' AND pronamespace::regnamespace::text IN ('platform', 'identity', 'org')
                UNION ALL SELECT concat_ws(' ', schemaname, viewname, definition) FROM pg_views
                    WHERE schemaname IN ('platform', 'identity', 'org')
                UNION ALL SELECT concat_ws(' ', grantee, privilege_type, table_schema, table_name, column_name)
                    FROM information_schema.column_privileges WHERE grantee IN ('proteofm_api', 'proteofm_worker')
                UNION ALL SELECT concat_ws(' ', conrelid::regclass, conname, pg_get_constraintdef(oid)) FROM pg_constraint
                    WHERE connamespace::regnamespace::text IN ('platform', 'identity', 'org')
                UNION ALL SELECT indexdef FROM pg_indexes WHERE schemaname IN ('platform', 'identity', 'org')) rules
            ORDER BY 1
            """, connection);
        var rules = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
        {
            rules.Add(reader.GetString(0));
        }

        return rules;
    }

    private static async Task<object?> ReadAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Token);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Token);
    }
}
