using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Two vendors at the same site know nothing of each other, in the portal and in the database itself.</summary>
public sealed class VendorIsolationTests(DatabaseFixture database, StorageFixture storage)
    : VendorTestBase(database, storage), IClassFixture<StorageFixture>
{
    /// <summary>Card S2-E: A and B cannot see the records of each other at the same facility.</summary>
    [Fact]
    public async Task TwoVendorsAtOneSiteDoNotSeeEachOther()
    {
        var (a, b) = (await HireAsync("Alpha"), await HireAsync("Beta"));
        await SucceedAsync(StepAsync(a.Client, a.Job, "Accept"));
        var file = await SucceedAsync(UploadAsync(a.Client, $"{PortalJobs}/{a.Job}/files"), HttpStatusCode.Created);
        await Organization.PassFilesAsync();

        Assert.Equal([a.Job], await JobsOfAsync(a.Client));
        Assert.Equal([b.Job], await JobsOfAsync(b.Client));
        Assert.Equal(NotFound, (await b.Client.GetAsync($"{PortalJobs}/{a.Job}")).Refusal);
        Assert.Equal(NotFound, (await b.Client.PostAsync(
            $"{PortalJobs}/{a.Job}/updates", new { step = "Submit", version = 2 })).Refusal);
        Assert.Equal(NotFound, (await b.Client.GetAsync($"{PortalJobs}/{a.Job}/files/{file.Id}/content")).Refusal);
        // Also not through the own job.
        Assert.Equal(NotFound, (await b.Client.GetAsync($"{PortalJobs}/{b.Job}/files/{file.Id}/content")).Refusal);
        Assert.Equal(NotFound, (await UploadAsync(b.Client, $"{PortalJobs}/{a.Job}/files")).Refusal);
    }

    /// <summary>
    /// The policies of the database hold also for a query that forgets the vendor. The queries here name no vendor.
    /// </summary>
    [Fact]
    public async Task TheDatabaseKeepsTheVendorsApartWithoutTheQueries()
    {
        var (a, b) = (await HireAsync("Alpha"), await HireAsync("Beta"));
        await AddDocumentAsync(a.Vendor);
        await FinishAsync(b);
        await SucceedAsync(Admin.PostAsync($"vendor-jobs/{b.Job}/rating", new { score = 2, comment = "Late." }));
        await SucceedAsync(Admin.PostAsync($"vendor-jobs/{a.Job}/service-notes", new { text = "They called." }));
        await UploadAsync(Admin, $"work-orders/{a.Work}/files");
        await PublishRuleAsync();
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await EnterAsync(connection, a.Vendor);

        Assert.Equal([a.Vendor], await IdsAsync(connection, "SELECT id FROM org.vendors"));
        Assert.Equal([a.Job], await IdsAsync(connection, "SELECT id FROM org.vendor_jobs"));
        Assert.Equal([a.Contract], await IdsAsync(connection, "SELECT id FROM org.vendor_contracts"));
        Assert.Equal([a.Access], await IdsAsync(connection, "SELECT id FROM org.vendor_accesses"));
        Assert.Equal([a.Job], await IdsAsync(connection, "SELECT job_id FROM org.vendor_access_jobs"));
        Assert.Equal([a.Work], await IdsAsync(connection, "SELECT id FROM org.work_orders"));
        // What the organization keeps for itself is hidden from the vendor that it is about, too.
        foreach (var query in new[]
        {
            "SELECT id FROM org.vendor_updates", "SELECT id FROM org.vendor_documents", "SELECT id FROM org.vendor_ratings",
            "SELECT facility_id FROM org.vendor_sites", "SELECT id FROM org.files",
            "SELECT id FROM org.automation_rules", "SELECT id FROM org.automation_versions", "SELECT name FROM org.status_names",
        })
        {
            Assert.Empty(await IdsAsync(connection, query));
        }

        // A write for the other vendor is refused as well.
        await using var write = new NpgsqlCommand("UPDATE org.vendor_jobs SET version = version + 1 WHERE id = $1", connection)
        {
            Parameters = { new() { Value = b.Job } },
        };
        Assert.Equal(0, await write.ExecuteNonQueryAsync(Token));
    }

    [Fact]
    public async Task TheDatabaseKeepsTranslationsFromEveryVendor()
    {
        var own = await HireAsync("Alpha");
        await Organization.ExecuteAsync(
            """
            WITH settings AS (
                INSERT INTO org.translation_settings (tenant_id, is_on, source_language, target_languages, provider, address,
                    protected_key, needs_review, sends_sensitive, version)
                VALUES ($1, false, 'tr', '{en}', 'LibreTranslate', 'https://translate.example.test', '\x00', false, false, 1)),
            glossary AS (
                INSERT INTO org.translation_glossaries (tenant_id, number, terms, published_by, published_at)
                VALUES ($1, 1, '[]', gen_random_uuid(), now()))
            INSERT INTO org.translations (tenant_id, id, kind, source_id, part_id, source_hash, language, glossary_number, state,
                texts, reviewed_by, reviewed_at, created_at, version)
            VALUES ($1, gen_random_uuid(), 'Work', $2, $2, sha256('text'), 'en', 1, 'Reviewed', '{}', gen_random_uuid(), now(), now(), 1)
            """,
            Organization.Id, own.Work);
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        string[] tables = ["org.translation_settings", "org.translation_glossaries", "org.translations"];

        // Nobody of a vendor: the rows are there, so that the empty answers below come from the policy.
        await EnterAsync(connection, null);
        foreach (var table in tables)
        {
            Assert.Equal([Organization.Id], await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }

        // Also the translation of the work that the vendor does: the portal shows the original.
        await EnterAsync(connection, own.Vendor);
        Assert.Equal([own.Work], await IdsAsync(connection, "SELECT id FROM org.work_orders"));
        foreach (var table in tables)
        {
            Assert.Empty(await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }

        await using var write = new NpgsqlCommand(
            """
            INSERT INTO org.translation_glossaries (tenant_id, number, terms, published_by, published_at)
            VALUES ($1, 2, '[]', gen_random_uuid(), now())
            """, connection)
        {
            Parameters = { new() { Value = Organization.Id } },
        };
        var refused = await Assert.ThrowsAsync<PostgresException>(() => write.ExecuteNonQueryAsync(Token));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        Assert.Contains("row-level security", refused.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDatabaseKeepsRecordingsAndSuggestionsFromEveryVendor()
    {
        var own = await HireAsync("Alpha");
        await Organization.ExecuteAsync(
            """
            WITH settings AS (
                INSERT INTO org.assistance_settings (tenant_id, transcribes, drafts, sends_sensitive, version)
                VALUES ($1, false, false, false, 1)),
            transcript AS (
                INSERT INTO org.transcripts (tenant_id, id, language, state, text, created_by, created_at, work_order_id, version)
                VALUES ($1, gen_random_uuid(), 'en', 'Off', 'T', gen_random_uuid(), now(), $2, 1)),
            run AS (
                INSERT INTO org.analysis_runs (tenant_id, id, kind, report, language, read_at, source_ids, work_ids, procedure_ids,
                    is_origin_known, digest, facts, unanswered, state, prompt_version, explanations, decision, created_by, created_at, version)
                VALUES ($1, gen_random_uuid(), 'Report', '{"id":"R01"}', 'en', now(), ARRAY[]::uuid[], ARRAY[$2]::uuid[],
                    ARRAY[]::uuid[], true, '\x00',
                    '[]', '[]', 'Off', 1, '[]', 'Open', gen_random_uuid(), now(), 1)),
            suggestion AS (
                INSERT INTO org.suggestions (tenant_id, id, facility_id, kind, source_text, source_version, language, state,
                    draft, fields, is_asset_decided, offered_grounds, cited_grounds, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), facility_id, 'Text', 'T', 1, 'en', 'Approved', 'Off', '[]', false,
                    ARRAY[]::uuid[], ARRAY[]::uuid[], gen_random_uuid(), now(), 2
                FROM org.work_orders WHERE id = $2 RETURNING id)
            INSERT INTO org.suggestion_decisions (tenant_id, suggestion_id, is_approved, work_order_id, is_existing_work,
                changes, decided_by, decided_at)
            SELECT $1, id, true, $2, false, '[]', gen_random_uuid(), now() FROM suggestion
            """,
            Organization.Id, own.Work);
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        string[] tables =
        [
            "org.analysis_runs", "org.assistance_settings", "org.transcripts", "org.suggestions", "org.suggestion_decisions",
        ];

        // Nobody of a vendor: the rows are there, so that the empty answers below come from the policy.
        await EnterAsync(connection, null);
        foreach (var table in tables)
        {
            Assert.Equal([Organization.Id], await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }

        // Also the words about the work that the vendor does.
        await EnterAsync(connection, own.Vendor);
        Assert.Equal([own.Work], await IdsAsync(connection, "SELECT id FROM org.work_orders"));
        foreach (var table in tables)
        {
            Assert.Empty(await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }
    }

    [Fact]
    public async Task TheDatabaseKeepsRisksProposalsAnalysesAndProductionFromEveryVendor()
    {
        var own = await HireAsync("Alpha");
        await Organization.ExecuteAsync(
            """
            WITH category AS (
                INSERT INTO org.asset_categories (tenant_id, id, code, name, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'RISK', 'Pumps with sensors', true, now(), 1) RETURNING id),
            asset AS (
                INSERT INTO org.assets (tenant_id, id, facility_id, category_id, code, name, criticality, operating_status,
                    is_active, created_at, version)
                SELECT $1, gen_random_uuid(), $2, id, 'RISK', 'Pump', 'Low', 'NotTracked', true, now(), 1
                FROM category RETURNING id),
            plan AS (
                INSERT INTO org.maintenance_plans (tenant_id, id, asset_id, next_at, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), id, '2099-01-01Z', gen_random_uuid(), now(), 1 FROM asset RETURNING id),
            mode AS (
                INSERT INTO org.failure_modes (tenant_id, id, name, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'Seal leak', true, now(), 1) RETURNING id),
            looked AS (
                INSERT INTO org.asset_risk_checks (tenant_id, asset_id, checked_at) SELECT $1, id, now() FROM asset),
            risk AS (
                INSERT INTO org.asset_risks (tenant_id, id, asset_id, kind, method, method_version, confidence, reason,
                    horizon_days, action, factors, sources, counts_work, observed_at, checked_at, version)
                SELECT $1, gen_random_uuid(), id, 'FailureTrend', 'm', 1, 'Low', 'SmallSample', 30, 'ReviewMaintenance', '[]',
                    '[]', false, now(), now(), 1 FROM asset),
            record AS (
                INSERT INTO org.production_records (tenant_id, id, asset_id, started_at, ended_at, unit, recorded_by,
                    recorded_at, version)
                SELECT $1, gen_random_uuid(), id, now() - interval '1 hour', now(), 'piece', gen_random_uuid(), now(), 1
                FROM asset),
            proposal AS (
                INSERT INTO org.interval_proposals (tenant_id, id, plan_id, plan_version, method, method_version, confidence,
                    reason, present_unit, present_every, proposed_unit, proposed_every, from_at, until_at, failures,
                    present_work_minutes, proposed_work_minutes, present_downtime_minutes, proposed_downtime_minutes,
                    planned_work_ids, repair_ids, created_by, created_at, state, version)
                SELECT $1, gen_random_uuid(), id, 1, 'm', 1, 'Low', 'SmallSample', 'Day', 60, 'Day', 30, now(), now(), 3, 1, 2,
                    2, 1, '{}', '{}', gen_random_uuid(), now(), 'Open', 1 FROM plan),
            analysis AS (
                INSERT INTO org.failure_analyses (tenant_id, id, asset_id, failure_mode_id, effect, cause, severity, occurrence,
                    detection, is_active, created_by, created_at, version)
                SELECT $1, gen_random_uuid(), asset.id, mode.id, 'E', 'C', 1, 1, 1, true, gen_random_uuid(), now(), 1
                FROM asset, mode RETURNING id)
            INSERT INTO org.failure_analysis_changes (tenant_id, id, analysis_id, effect, cause, severity, occurrence, detection,
                is_active, reason, changed_by, changed_at)
            SELECT $1, gen_random_uuid(), id, 'E', 'C', 1, 1, 1, true, 'R', gen_random_uuid(), now() FROM analysis
            """,
            Organization.Id, Organization.FacilityId);
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        string[] tables =
        [
            "org.asset_risks", "org.interval_proposals", "org.failure_analyses", "org.failure_analysis_changes",
            "org.production_records",
        ];

        // Nobody of a vendor: the rows are there, so that the empty answers below come from the policy.
        await EnterAsync(connection, null);
        foreach (var table in tables)
        {
            Assert.Equal([Organization.Id], await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }

        await EnterAsync(connection, own.Vendor);
        foreach (var table in tables)
        {
            Assert.Empty(await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }

        // Only the worker keeps the times of its checks. The connection of the portal has no right to them, whoever asks.
        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => IdsAsync(connection, "SELECT tenant_id FROM org.asset_risk_checks"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task TheDatabaseKeepsManualsAndTheirStepsFromEveryVendor()
    {
        var own = await HireAsync("Alpha");
        await Organization.ExecuteAsync(
            """
            WITH category AS (
                INSERT INTO org.asset_categories (tenant_id, id, code, name, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'PUMPS', 'Pumps', true, now(), 1) RETURNING id),
            asset AS (
                INSERT INTO org.assets (tenant_id, id, facility_id, category_id, code, name, criticality, operating_status,
                    is_active, created_at, version)
                SELECT $1, gen_random_uuid(), $2, id, 'PUMP-1', 'Pump', 'Low', 'NotTracked', true, now(), 1
                FROM category RETURNING id),
            procedure AS (
                INSERT INTO org.procedures (tenant_id, id, code, title, description, draft, is_active, created_at, version)
                VALUES ($1, gen_random_uuid(), 'MANUAL', 'P', 'D', '{"format":1,"sections":[]}', true, now(), 1)
                RETURNING id),
            number AS (SELECT gen_random_uuid() AS id),
            manual AS (
                INSERT INTO org.manuals (tenant_id, id, series_id, title, manufacturer, model, edition, starts_on, created_by,
                    created_at, version)
                SELECT $1, id, id, 'T', 'M', 'X', '1', '2026-01-01', gen_random_uuid(), now(), 1 FROM number RETURNING id),
            suggestion AS (
                INSERT INTO org.manual_suggestions (tenant_id, id, asset_id, manual_id, language, state, steps, created_by,
                    created_at, version)
                SELECT $1, gen_random_uuid(), asset.id, manual.id, 'en', 'Waiting', '[]', gen_random_uuid(), now(), 1
                FROM asset, manual)
            INSERT INTO org.procedure_sources (tenant_id, procedure_id, field_id, manual_id, page, quote, is_quote_checked)
            SELECT $1, procedure.id, gen_random_uuid(), manual.id, 1, 'Q', false FROM procedure, manual
            """,
            Organization.Id, Organization.FacilityId);
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        string[] tables = ["org.manuals", "org.manual_suggestions", "org.procedure_sources"];

        // Nobody of a vendor: the rows are there, so that the empty answers below come from the policy.
        await EnterAsync(connection, null);
        foreach (var table in tables)
        {
            Assert.Equal([Organization.Id], await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }

        await EnterAsync(connection, own.Vendor);
        foreach (var table in tables)
        {
            Assert.Empty(await IdsAsync(connection, $"SELECT tenant_id FROM {table}"));
        }
    }

    /// <summary>A person of a vendor never gets a role, a team or a department, whoever writes it.</summary>
    [Fact]
    public async Task APersonOfAVendorNeverGetsARole()
    {
        var hired = await HireAsync("Alpha");
        var member = (Guid)(await Organization.ExecuteAsync(
            "SELECT membership_id FROM org.vendor_accesses WHERE id = $1", hired.Access))!;

        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => Organization.GrantAsync(member, Organization.FacilityId, Role.Technician));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        string[] permissions = ["ViewAssets"];
        var profile = await SucceedAsync(
            Admin.PostAsync("role-profiles", new { name = "Clerk", permissions }), HttpStatusCode.Created);
        var own = await Admin.PutAsync($"members/{member}/role-profiles", new
        {
            version = await MemberVersionAsync(member),
            grants = new[] { new { profileId = profile.Id, facilityId = (Guid?)null } },
        });
        Assert.Equal(HttpStatusCode.NotFound, own.Status);
        var written = await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(
            """
            INSERT INTO identity.role_profile_grants (tenant_id, id, membership_id, profile_id, created_at)
            SELECT tenant_id, gen_random_uuid(), $1, id, now() FROM identity.role_profiles WHERE id = $2
            """,
            member, profile.Id));
        Assert.Equal(PostgresErrorCodes.CheckViolation, written.SqlState);
        var search = $"members?search={Uri.EscapeDataString(hired.Email)}";
        Assert.Empty(ItemsOf(await Admin.ReadAsync(search)));
        var team = await CreateTeamAsync();
        var joined = await Admin.PutAsync(
            $"teams/{team}/members", new { version = await VersionOfAsync("teams", team), memberIds = new[] { member } });
        Assert.Equal(HttpStatusCode.BadRequest, joined.Status);
        Assert.Contains("memberIds", joined.Fields);
    }

    /// <summary>
    /// The way back: the organization finds a person of a vendor in none of its lists of people, and gives them nothing.
    /// </summary>
    [Fact]
    public async Task APersonOfAVendorStandsInNoListAndGetsNothing()
    {
        var hired = await HireAsync("Alpha");
        var outsider = (Guid)(await Organization.ExecuteAsync(
            "SELECT membership_id FROM org.vendor_accesses WHERE id = $1", hired.Access))!;
        var site = $"facilityId={Organization.FacilityId}";
        foreach (var path in new[]
        {
            "members", "work-type-grants", "conversations/people", $"workforce?{site}", $"work-orders/assignees?{site}",
            $"work-orders/{hired.Work}/mention-candidates", $"work-orders/{hired.Work}/pdf/recipients",
        })
        {
            var list = (await Admin.ReadAsync(path)).ToString();
            Assert.False(list.Contains($"{outsider}", StringComparison.OrdinalIgnoreCase), path);
            Assert.False(list.Contains(hired.Email, StringComparison.OrdinalIgnoreCase), path);
        }

        var limit = await Admin.PutAsync(
            $"work-type-grants/{outsider}",
            new { version = await MemberVersionAsync(outsider), workTypeIds = new[] { WorkType } });
        Assert.Equal(NotFound, limit.Refusal);
        var work = await Admin.PutAsync(
            $"work-orders/{await CreateWorkOfAsync(Category)}/assignment", new { version = 1, assigneeId = outsider });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, work.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsync("conversations", new { personId = outsider })).Status);
    }

    /// <summary>A plan for later may not name a person of a vendor either.</summary>
    [Fact]
    public async Task ARuleOrAProcedureNamesNobodyOfAVendor()
    {
        var hired = await HireAsync("Alpha");
        var outsider = (Guid)(await Organization.ExecuteAsync(
            "SELECT membership_id FROM org.vendor_accesses WHERE id = $1", hired.Access))!;

        var rule = Guid.NewGuid();
        await SucceedAsync(Admin.PutAsync("request-routing", new
        {
            version = (await Admin.ReadAsync("request-routing")).GetProperty("version").GetInt32(),
            rules = new[]
            {
                new
                {
                    id = rule,
                    name = "Rule",
                    order = 1,
                    conditions = new { categoryId = Category },
                    result = new { target = new { assigneeId = outsider } },
                },
            },
        }));
        var routing = await Admin.PostAsync("request-routing/publish", new
        {
            version = (await Admin.ReadAsync("request-routing")).GetProperty("version").GetInt32(),
        });
        Assert.Equal([$"rules.{rule}.target"], routing.Fields);

        var rules = $"work-types/{WorkType}/field-rules";
        var draft = await SucceedAsync(Admin.PutAsync($"{rules}/draft", new
        {
            version = (await Admin.ReadAsync(rules)).GetProperty("version").GetInt32(),
            conditions = new[] { new { id = Guid.NewGuid(), stage = "Start", kind = "AuthorizedPerson", memberId = outsider } },
        }));
        Assert.Equal("UnknownTarget", TextOf(Assert.Single(RowsOf(draft.Body, "faults")), "kind"));

        var procedure = await SucceedAsync(
            Admin.PostAsync("procedures", new { code = "P-1", title = "Check the pump" }), HttpStatusCode.Created);
        var saved = await SucceedAsync(Admin.PutAsync($"procedures/{procedure.Id}/draft", new
        {
            version = 1,
            definition = new
            {
                sections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        title = "Pump",
                        fields = new[]
                        {
                            new { type = "text", id = Guid.NewGuid(), phase = "Work", label = "Remarks", responsibleId = outsider },
                        },
                    },
                },
            },
        }));
        Assert.Equal("UnknownPerson", TextOf(Assert.Single(RowsOf(saved.Body, "faults")), "kind"));
    }

    [Fact]
    public async Task AnAssetOfAVendorStandsAtOneOfItsSites()
    {
        var elsewhere = await Admin.AddFacilityAsync("SOUTH");
        var asset = await AddAssetAsync("S-1", elsewhere);

        var refused = await Admin.PostAsync("vendors", VendorOf("Alpha", new { assetIds = new[] { asset } }));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains("assetIds", refused.Fields);
        var vendor = await AddVendorAsync("Beta");
        // Around the service, the database says it itself.
        var failure = await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(
            "INSERT INTO org.vendor_assets (tenant_id, vendor_id, asset_id) VALUES ($1, $2, $3)",
            Organization.Id, vendor, asset));
        Assert.Equal("tr_vendor_assets_site", failure.ConstraintName);
    }

    private async Task PublishRuleAsync()
    {
        string[] recipients = ["Planner"];
        var rule = await SucceedAsync(
            Admin.PostAsync("automation-rules", new
            {
                name = "Tell the planners",
                definition = new
                {
                    trigger = "WorkCreated",
                    condition = new { },
                    action = new { kind = "Notify", recipients },
                },
            }),
            HttpStatusCode.Created);
        await SucceedAsync(Admin.PostAsync($"automation-rules/{rule.Id}/publish", new { version = 1 }));
    }

    private async Task AddDocumentAsync(Guid vendor) => await SucceedAsync(
        Admin.PostAsync($"vendors/{vendor}/documents", new { kind = "Insurance", name = "Liability", noticeDays = 30 }),
        HttpStatusCode.Created);

    private async Task EnterAsync(NpgsqlConnection connection, Guid? vendor)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.vendor_id', $2, true)", connection)
        {
            Parameters = { new() { Value = $"{Organization.Id}" }, new() { Value = $"{vendor}" } },
        };
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<IReadOnlyList<Guid>> IdsAsync(NpgsqlConnection connection, string query)
    {
        await using var command = new NpgsqlCommand(query, connection);
        await using var reader = await command.ExecuteReaderAsync(Token);
        List<Guid> ids = [];
        while (await reader.ReadAsync(Token))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }
}
