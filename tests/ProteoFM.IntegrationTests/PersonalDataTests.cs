using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(SendsMail))]
public sealed class PersonalDataTests(DatabaseFixture database, MailFixture mail) : IAsyncLifetime
{
    private const string Requests = "/api/v1/profile/data-requests";
    private const string Leave = "/api/v1/profile/leave";
    private const string Close = "/api/v1/profile/close";
    private const string Admin = "personal-data-requests";
    private const string PersonRows =
        "SELECT json_build_array((SELECT row_to_json(u) FROM identity.users u WHERE u.email = $1), "
        + "(SELECT json_agg(m ORDER BY m.id) FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
        + "WHERE u.email = $1), (SELECT json_agg(a ORDER BY a.id) FROM identity.role_assignments a "
        + "JOIN identity.memberships m ON m.id = a.membership_id JOIN identity.users u ON u.id = m.user_id "
        + "WHERE u.email = $1))::text";

    private static readonly Credentials Proof = new(TestOrganization.Password, null, null);

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private readonly List<BrowserClient> browsers = [];
    private ApiHost api = null!;
    private TestOrganization left = null!;
    private TestOrganization right = null!;
    private OrganizationClient leftAdmin = null!;
    private OrganizationClient rightAdmin = null!;
    private string email = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>One person who belongs to two organizations.</summary>
    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        left = await TestOrganization.CreateAsync(database);
        right = await TestOrganization.CreateAsync(database);
        email = $"pat@{left.Slug}.test";
        await left.AddMemberAsync(email, Role.Technician);
        await right.AddMemberAsync(email, Role.Planner);
        leftAdmin = new OrganizationClient(await OpenAsync(left), left);
        rightAdmin = new OrganizationClient(await OpenAsync(right), right);
    }

    public async ValueTask DisposeAsync()
    {
        browsers.ForEach(browser => browser.Dispose());
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task CreatingARequestDeletesNothing()
    {
        var person = await OpenAsync(left, email);
        var before = await left.ExecuteAsync(PersonRows, email);

        var created = await AskAsync(person);

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal(("Open", "Deletion", true), (
            Text(created.Body, "status"), Text(created.Body, "kind"),
            created.Body.GetProperty("isOwnOrganization").GetBoolean()));
        Assert.Empty(created.Body.GetProperty("fields").EnumerateArray());
        Assert.Equal(before, await left.ExecuteAsync(PersonRows, email));
        Assert.Equal(email, Text((await FindMemberAsync(leftAdmin))!.Value, "email"));
        Assert.Equal(0L, await CountAuditAsync(left, "personal_data.cleared"));
    }

    [Fact]
    public async Task LeavingOneOrganizationKeepsTheMembershipInTheOther()
    {
        var person = await OpenAsync(left, email);
        var elsewhere = await OpenAsync(right, email);

        var answer = await SendAsync(person, Leave, Proof);

        Assert.Equal(HttpStatusCode.NoContent, answer.Status);
        Assert.Null(person.SessionKey);
        Assert.Equal((false, true), (await IsActiveAsync(left), await IsActiveAsync(right)));
        using var stillOpen = await elsewhere.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, stillOpen.StatusCode);
        using var refused = await person.SignInAsync(left.Slug, email, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        using var accepted = await person.SignInAsync(right.Slug, email, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.Equal(1L, await CountAuditAsync(left, "member.left"));
        Assert.Equal(0L, await CountAuditAsync(left, "personal_data.cleared"));
    }

    [Fact]
    public async Task AnAdministratorCannotReachTheRequestOfAnotherOrganization()
    {
        var request = await AskAsync(await OpenAsync(left, email));
        var admin = browsers[1];

        var listed = await rightAdmin.ReadAsync(Admin);
        var through = await DecideAsync(rightAdmin, request.Id, "approve", 1);
        var reject = await DecideAsync(rightAdmin, request.Id, "reject", 1);
        using var read = await admin.GetAsync($"/api/v1/orgs/{left.Id}/{Admin}");
        using var write = await admin.PostAsync(
            $"/api/v1/orgs/{left.Id}/{Admin}/{request.Id}/approve", new { reason = "No.", version = 1 });

        Assert.Empty(listed.GetProperty("items").EnumerateArray());
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), through.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), reject.Refusal);
        Assert.False(read.IsSuccessStatusCode);
        Assert.False(write.IsSuccessStatusCode);
        Assert.Equal("Open", Text(Assert.Single(await ListAsync(leftAdmin)), "status"));
    }

    [Fact]
    public async Task OnlyARightInTheOrganizationOpensTheRequests()
    {
        var request = await AskAsync(await OpenAsync(left, email));
        var manager = $"manager@{left.Slug}.test";
        await left.AddMemberAsync(manager, Role.FacilityAdmin);
        var client = new OrganizationClient(await OpenAsync(left, manager), left);

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await client.GetAsync(Admin)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await DecideAsync(client, request.Id, "approve", 1)).Refusal);
    }

    [Fact]
    public async Task NobodyDecidesTheOwnRequest()
    {
        var second = $"second@{left.Slug}.test";
        await left.AddMemberAsync(second, Role.OrgAdmin);
        var browser = await OpenAsync(left, second);
        var request = await AskAsync(browser);
        var client = new OrganizationClient(browser, left);

        var refused = await DecideAsync(client, request.Id, "approve", 1);

        Assert.Equal((HttpStatusCode.Forbidden, "personal_data.own_request"), refused.Refusal);
        Assert.True(Assert.Single(await ListAsync(client)).GetProperty("isOwn").GetBoolean());
        Assert.False(Assert.Single(await ListAsync(leftAdmin)).GetProperty("isOwn").GetBoolean());
    }

    [Theory]
    [InlineData(Requests)]
    [InlineData(Leave)]
    [InlineData(Close)]
    public async Task NothingHappensBeforeThePersonIsConfirmed(string path)
    {
        var person = await OpenAsync(left, email);
        var before = await left.ExecuteAsync(
            "SELECT is_active FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
            + "WHERE m.tenant_id = $1 AND u.email = $2", left.Id, email);
        object wrong = path == Requests
            ? new { kind = "Deletion", confirmation = new { password = "wrong" } }
            : new { password = "wrong" };
        object missing = path == Requests ? new { kind = "Deletion" } : new { };

        var first = await SendAsync(person, path, wrong);
        var second = await SendAsync(person, path, missing);

        Assert.Equal((HttpStatusCode.BadRequest, "auth.verification_failed"), first.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "auth.verification_failed"), second.Refusal);
        Assert.Empty(await ListAsync(leftAdmin));
        Assert.Equal(before, await IsActiveAsync(left));
        Assert.NotNull(person.SessionKey);
    }

    [Fact]
    public async Task ACorrectionNeedsWordsAndChangesNothingByItself()
    {
        var person = await OpenAsync(left, email);
        var empty = await SendAsync(person, Requests, new { kind = "Correction", confirmation = Proof });
        var unknown = await SendAsync(person, Requests, new { confirmation = Proof });
        var created = await SendAsync(
            person, Requests, new { kind = "Correction", details = " The name is wrong. ", confirmation = Proof });
        var before = await left.ExecuteAsync(PersonRows, email);

        var approved = await DecideAsync(leftAdmin, created.Id, "approve", 1);

        Assert.Equal(["details"], empty.Fields);
        Assert.Equal(["kind"], unknown.Fields);
        Assert.Equal("The name is wrong.", Text(created.Body, "details"));
        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Empty(approved.Body.GetProperty("fields").EnumerateArray());
        Assert.Equal(before, await left.ExecuteAsync(PersonRows, email));
    }

    [Fact]
    public async Task ARejectedRequestClearsNothingAndCanBeAskedAgain()
    {
        var person = await OpenAsync(left, email);
        var request = await AskAsync(person);

        var silent = await leftAdmin.PostAsync($"{Admin}/{request.Id}/reject", new { reason = " ", version = 1 });
        var rejected = await DecideAsync(leftAdmin, request.Id, "reject", 1);
        await SendAsync(person, Leave, Proof);

        Assert.Equal(["reason"], silent.Fields);
        Assert.Equal(("Rejected", "Because.", "Admin"), (
            Text(rejected.Body, "status"), Text(rejected.Body, "reason"), Text(rejected.Body, "decidedByName")));
        Assert.Equal(email, Text((await FindMemberAsync(leftAdmin))!.Value, "displayName"));
        Assert.Equal(1L, await CountAuditAsync(left, "personal_data.rejected"));
        Assert.Equal(0L, await CountAuditAsync(left, "personal_data.cleared"));

        var elsewhere = await OpenAsync(right, email);
        await DecideAsync(rightAdmin, (await AskAsync(elsewhere)).Id, "reject", 1);
        Assert.Equal(HttpStatusCode.Created, (await AskAsync(elsewhere)).Status);
    }

    [Fact]
    public async Task RepeatingARequestOrADecisionStartsNoSecondDeletion()
    {
        var person = await OpenAsync(left, email);
        var key = Guid.NewGuid().ToString();
        var body = new { kind = "Deletion", confirmation = Proof };
        var request = await SendAsync(person, Requests, body, key);
        var replayed = await SendAsync(person, Requests, body, key);
        var again = await AskAsync(person);
        var decision = new { reason = "Because.", version = 1 };
        var decisionKey = Guid.NewGuid().ToString();
        await leftAdmin.PostAsync($"{Admin}/{request.Id}/approve", decision, decisionKey);
        var whileApproved = await AskAsync(person);
        await SendAsync(person, Leave, Proof);
        var done = Assert.Single(await ListAsync(leftAdmin));

        var repeated = await leftAdmin.PostAsync($"{Admin}/{request.Id}/approve", decision, decisionKey);
        var stale = await DecideAsync(leftAdmin, request.Id, "approve", 1);
        var closed = await DecideAsync(leftAdmin, request.Id, "approve", done.GetProperty("version").GetInt32());

        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), replayed.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "personal_data.already_requested"), again.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "personal_data.already_requested"), whileApproved.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), repeated.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "personal_data.closed"), closed.Refusal);
        Assert.Equal(done.GetRawText(), Assert.Single(await ListAsync(leftAdmin)).GetRawText());
        Assert.Equal((1L, 1L), (
            await CountAuditAsync(left, "personal_data.approved"), await CountAuditAsync(left, "personal_data.cleared")));
        Assert.Equal(1L, await CountEventsAsync(left));
    }

    [Fact]
    public async Task ParallelRequestsAndDecisionsCountOnce()
    {
        var person = await OpenAsync(left, email);

        var asked = await Task.WhenAll(AskAsync(person), AskAsync(person));
        var request = Assert.Single(await ListAsync(leftAdmin));
        await SendAsync(person, Leave, Proof);
        var id = request.GetProperty("id").GetGuid();
        var decided = await Task.WhenAll(
            DecideAsync(leftAdmin, id, "approve", 1), DecideAsync(leftAdmin, id, "approve", 1));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], asked.Select(answer => answer.Status).Order());
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], decided.Select(answer => answer.Status).Order());
        Assert.Equal(1L, await CountAuditAsync(left, "personal_data.cleared"));
        Assert.Equal(1L, await CountEventsAsync(left));
    }

    [Fact]
    public async Task ResultAndPendingFieldsAreVisible()
    {
        var person = await OpenAsync(left, email);
        var request = await AskAsync(person);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);
        var own = Assert.Single(await ListOwnAsync(person));
        await SendAsync(person, Leave, Proof);
        var elsewhere = Assert.Single(await ListOwnAsync(await OpenAsync(right, email)));
        var after = Assert.Single(await ListAsync(leftAdmin));

        string[] waiting =
        [
            "Profile Pending StillMember", "Copies Pending StillMember", "Account Pending AccountInUse",
            "WorkHistory Kept WorkEvidence", "AuditTrail Kept Traceability",
        ];
        string[] cleared =
        [
            "Profile Cleared ", "Copies Cleared ", "Account Pending AccountInUse", "WorkHistory Kept WorkEvidence",
            "AuditTrail Kept Traceability",
        ];
        Assert.Equal(waiting, FieldsOf(approved.Body));
        Assert.Equal(waiting, FieldsOf(own));
        Assert.Equal(cleared, FieldsOf(elsewhere));
        Assert.Equal(cleared, FieldsOf(after));
        Assert.Equal(("Approved", "Because.", "Example", false), (
            Text(elsewhere, "status"), Text(elsewhere, "reason"), Text(elsewhere, "organizationName"),
            elsewhere.GetProperty("isOwnOrganization").GetBoolean()));
        Assert.Equal(JsonValueKind.String, elsewhere.GetProperty("clearedAt").ValueKind);
    }

    [Fact]
    public async Task ClearingHidesThePersonHereAndNowhereElse()
    {
        var person = await OpenAsync(left, email);
        var member = await leftAdmin.MemberAsync(email);
        var userId = await left.ExecuteAsync("SELECT id FROM identity.users WHERE email = $1", email);
        await left.ExecuteAsync(
            "WITH admin AS (SELECT id FROM identity.memberships WHERE tenant_id = $1 AND is_emergency_admin) "
            + "INSERT INTO identity.invitations (tenant_id, id, email, normalized_email, status, "
            + "invited_by_membership_id, created_at, expires_at, version) SELECT $1, gen_random_uuid(), $2, upper($2), "
            + "'Accepted', id, now(), now(), 1 FROM admin", left.Id, email);
        const string Phone = "+12025550142";
        const string Shared = "+12025550143";
        const string PhoneRows =
            "SELECT (SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND phone = $2) "
            + "+ (SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1 AND phone = $2)";
        await left.ExecuteAsync(
            "UPDATE identity.users SET phone_number = $1, phone_number_confirmed = true WHERE email = $2", Phone, email);
        foreach (var organization in new[] { left, right })
        {
            await organization.ExecuteAsync(
                "WITH code AS (INSERT INTO identity.phone_codes (tenant_id, id, subject_id, phone, code_hash, code_key, "
                + "tries, created_at, expires_at) VALUES ($1, gen_random_uuid(), gen_random_uuid(), $2, "
                + "sha256('hash'), sha256('key'), 0, now(), now())) "
                + "INSERT INTO identity.invitations (tenant_id, id, phone, status, invited_by_membership_id, created_at, "
                + "expires_at, version) SELECT $1, gen_random_uuid(), $2, 'Pending', id, now(), now(), 1 "
                + "FROM identity.memberships WHERE tenant_id = $1 AND is_emergency_admin", organization.Id, Phone);
        }

        // Somebody else was invited at a number that this person also gave.
        await left.ExecuteAsync(
            "WITH link AS (INSERT INTO identity.join_links (tenant_id, id, facility_id, role, code_hash, created_at, "
            + "expires_at, max_uses, uses, version) VALUES ($1, gen_random_uuid(), $2, 'Requester', "
            + "sha256(gen_random_uuid()::text::bytea), now(), now(), 1, 1, 1) RETURNING id), "
            + "request AS (INSERT INTO identity.join_requests (tenant_id, id, join_link_id, user_id, facility_id, role, "
            + "email, display_name, phone, status, created_at, version) SELECT $1, gen_random_uuid(), id, $3, $2, "
            + "'Requester', $4, 'Pat', $5, 'Approved', now(), 1 FROM link) "
            + "INSERT INTO identity.invitations (tenant_id, id, email, normalized_email, phone, status, "
            + "invited_by_membership_id, created_at, expires_at, version) SELECT $1, gen_random_uuid(), 'sam@north.test', "
            + "'SAM@NORTH.TEST', $5, 'Pending', id, now(), now(), 1 FROM identity.memberships "
            + "WHERE tenant_id = $1 AND is_emergency_admin", left.Id, left.FacilityId, userId!, email, Shared);

        var work = await CreateWorkAsync(member);
        var comment = await new OrganizationClient(person, left).PostAsync(
            $"work-orders/{work}/comments", new { text = "The seal is worn.", mentions = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.Created, comment.Status);
        var audit = await left.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND actor_user_id = $2", left.Id, userId!);
        var other = await right.ExecuteAsync(
            "SELECT row_to_json(m)::text FROM identity.memberships m WHERE tenant_id = $1 AND user_id = $2",
            right.Id, userId!);
        var request = await SendAsync(
            person, Requests, new { kind = "Deletion", details = "Call me.", confirmation = Proof });
        await SendAsync(person, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        var neutral = $"#{member.ToString()[^8..]}";
        Assert.Equal(neutral, Text(approved.Body, "displayName"));
        Assert.Equal(JsonValueKind.Null, approved.Body.GetProperty("email").ValueKind);
        Assert.Equal(JsonValueKind.Null, approved.Body.GetProperty("details").ValueKind);
        var written = Assert.Single(ItemsOf(await leftAdmin.ReadAsync($"work-orders/{work}/comments")));
        Assert.Equal((neutral, "The seal is worn."), (Text(written, "authorName"), Text(written, "text")));
        Assert.Equal(0L, await left.ExecuteAsync(
            "SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND (email = $2 OR normalized_email = upper($2))",
            left.Id, email));
        Assert.Equal([0L, 2L], [
            await left.ExecuteAsync(PhoneRows, left.Id, Phone), await right.ExecuteAsync(PhoneRows, right.Id, Phone)]);
        Assert.Equal([1L, 1L, 0L], [
            await left.ExecuteAsync(
                "SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND phone = $2 AND status = 'Pending' "
                + "AND email = 'sam@north.test'", left.Id, Shared),
            await left.ExecuteAsync(
                "SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1 AND phone IS NULL AND code_hash IS NULL "
                + "AND code_key IS NULL", left.Id),
            await left.ExecuteAsync(
                "SELECT count(*) FROM identity.join_requests WHERE tenant_id = $1 AND phone IS NOT NULL", left.Id)]);
        Assert.Equal(Phone, await right.ExecuteAsync("SELECT phone_number FROM identity.users WHERE email = $1", email));
        Assert.True((long)(await left.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND actor_user_id = $2",
            left.Id, userId!))! > (long)audit!);
        Assert.Equal(other, await right.ExecuteAsync(
            "SELECT row_to_json(m)::text FROM identity.memberships m WHERE tenant_id = $1 AND user_id = $2",
            right.Id, userId!));
        Assert.Equal(email, Text((await FindMemberAsync(rightAdmin))!.Value, "displayName"));
        Assert.Equal(email, await right.ExecuteAsync("SELECT email FROM identity.users WHERE id = $1", userId!));
        Assert.Null(await FindMemberAsync(leftAdmin));
        var back = await leftAdmin.PostAsync(
            $"members/{member}/activate", new { version = await VersionAsync(left, member) });
        Assert.Equal((HttpStatusCode.Conflict, "member.cannot_reopen"), back.Refusal);
    }

    [Fact]
    public async Task ClearingDeletesThePhotosOfARequestThatWasNotSent()
    {
        const string Add =
            "INSERT INTO org.files (tenant_id, id, purpose, work_order_id, name, content_type, size, created_by, created_at) "
            + "SELECT $1, $2, $3, (SELECT id FROM org.work_orders WHERE tenant_id = $1 AND $3 = 'Request' LIMIT 1), 'F', "
            + "'image/jpeg', 1, id, now() FROM identity.users WHERE email = $4";
        const string Kept = "SELECT count(*) FROM org.files WHERE id = $1";
        var person = await OpenAsync(left, email);
        await CreateWorkAsync(await leftAdmin.MemberAsync(email));
        var (unsent, sent, elsewhere) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await left.ExecuteAsync(Add, left.Id, unsent, "Answer", email);
        await left.ExecuteAsync(Add, left.Id, sent, "Request", email);
        await right.ExecuteAsync(Add, right.Id, elsewhere, "Answer", email);
        var request = await AskAsync(person);
        await SendAsync(person, Leave, Proof);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(leftAdmin, request.Id, "approve", 1)).Status);

        Assert.Equal(0L, await left.ExecuteAsync(Kept, unsent));
        Assert.Equal(1L, await left.ExecuteAsync(Kept, sent));
        Assert.Equal(1L, await right.ExecuteAsync(Kept, elsewhere));
        Assert.Equal($"{unsent}", await left.ExecuteAsync(
            "SELECT string_agg(deduplication_key, ',') FROM platform.outbox WHERE tenant_id = $1 AND type = 'file.deleted'",
            left.Id));
    }

    [Fact]
    public async Task ClearingForgetsTheLeaveTheZonesAndTheQualifications()
    {
        var member = await leftAdmin.MemberAsync(email);
        await left.ExecuteAsync(
            "WITH absence AS (INSERT INTO org.absences (tenant_id, id, membership_id, starts_at, ends_at, created_at) "
            + "VALUES ($1, gen_random_uuid(), $2, now(), now() + interval '1 day', now()) RETURNING id), "
            + "zone AS (INSERT INTO org.service_zones (tenant_id, id, name, is_active, created_at, version) "
            + "VALUES ($1, gen_random_uuid(), 'East', true, now(), 1) RETURNING id), "
            + "zone_member AS (INSERT INTO org.service_zone_members (tenant_id, service_zone_id, membership_id) "
            + "SELECT $1, id, $2 FROM zone), "
            + "skill AS (INSERT INTO org.skills (tenant_id, id, name, work_type_ids, needs_qualification, is_active, "
            + "created_at, version) VALUES ($1, gen_random_uuid(), 'K', '{}', true, true, now(), 1) RETURNING id), "
            + "file AS (INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at) "
            + "VALUES ($1, gen_random_uuid(), 'Qualification', 'proof.pdf', 'application/pdf', 1, gen_random_uuid(), "
            + "now()) RETURNING id), "
            + "qualification AS (INSERT INTO org.qualifications (tenant_id, id, membership_id, skill_id, valid_from, "
            + "file_id, created_by, created_at) SELECT $1, gen_random_uuid(), $2, skill.id, current_date, file.id, "
            + "gen_random_uuid(), now() FROM skill, file) "
            + "INSERT INTO org.leave_requests (tenant_id, id, membership_id, first_day, last_day, status, absence_id, "
            + "created_at, version) SELECT $1, gen_random_uuid(), $2, current_date, current_date, 'Approved', id, now(), 1 "
            + "FROM absence",
            left.Id, member);
        await left.ExecuteAsync(
            "WITH person AS (INSERT INTO org.outside_people (tenant_id, id, source_system, outside_id, membership_id, "
            + "created_by, created_at) VALUES ($1, gen_random_uuid(), 'staff', 'P-1', $2, gen_random_uuid(), now()) "
            + "RETURNING id), "
            + "period AS (INSERT INTO org.outside_availabilities (tenant_id, id, outside_person_id, membership_id, "
            + "source_system, record_key, review, received_at, version, starts_at, ends_at, state) "
            + "SELECT $1, gen_random_uuid(), id, $2, 'staff', 'A-1', 'None', now(), 1, now(), now() + interval '1 day', "
            + "'Away' FROM person) "
            + "INSERT INTO org.outside_certificates (tenant_id, id, outside_person_id, membership_id, source_system, "
            + "record_key, review, received_at, version, skill_id, valid_from, is_withdrawn) "
            + "SELECT $1, gen_random_uuid(), person.id, $2, 'staff', 'C-1', 'None', now(), 1, skill.id, current_date, false "
            + "FROM person, org.skills skill WHERE skill.tenant_id = $1",
            left.Id, member);
        await left.ExecuteAsync(
            "WITH connector AS (INSERT INTO org.connectors (tenant_id, id, name, source_system, key_hash, scopes, "
            + "facility_ids, created_by, created_at, valid_until, webhook_events, version) VALUES ($1, gen_random_uuid(), "
            + "'C', 'staff', decode(md5($1::text), 'hex'), ARRAY['SendPeople'], ARRAY[$2::uuid], gen_random_uuid(), now(), "
            + "now() + interval '1 day', ARRAY[]::text[], 1) RETURNING id), "
            + "entry AS (SELECT * FROM (VALUES "
            + "('Availability', 'A-1', 'Applied', '{\"availability\": {\"person\": \"P-1\", \"state\": \"Away\", "
            + "\"startsAt\": \"2026-01-01T00:00:00Z\", \"endsAt\": \"2026-01-02T00:00:00Z\"}}'), "
            + "('Certificate', 'C-1', 'Failed', '{\"certificate\": {\"person\": \" P-1 \", \"skill\": \"K\", "
            + "\"validFrom\": \"2026-01-01\"}}'), "
            + "('Certificate', 'C-2', 'Failed', '{\"certificate\": {\"person\": \"P-12\", \"skill\": \"K\", "
            + "\"validFrom\": \"2026-01-01\"}}')) one (kind, key, state, content)) "
            + "INSERT INTO org.inbox_events (tenant_id, id, connector_id, source_system, kind, external_key, "
            + "external_version, facility_id, payload, content_hash, state, attempts, error_fields, received_at, "
            + "applied_at, version) SELECT $1, gen_random_uuid(), connector.id, 'staff', kind, key, 1, $2, "
            + "jsonb_build_object('kind', kind, 'key', key, 'version', 1, 'facilityId', $2::uuid) || content::jsonb, "
            + "decode('00', 'hex'), state, 1, ARRAY[]::text[], now(), CASE state WHEN 'Applied' THEN now() END, 1 "
            + "FROM connector, entry",
            left.Id, left.FacilityId);
        // A notification of somebody else about the leave does not stand in the way.
        await left.ExecuteAsync(
            "INSERT INTO org.notifications (tenant_id, id, user_id, leave_request_id, kind, event_key, created_at) "
            + "SELECT $1, gen_random_uuid(), gen_random_uuid(), id, 'LeaveRequested', 'L', now() "
            + "FROM org.leave_requests WHERE tenant_id = $1",
            left.Id);
        var person = await OpenAsync(left, email);
        var request = await AskAsync(person);
        await SendAsync(person, Leave, Proof);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(leftAdmin, request.Id, "approve", 1)).Status);

        string[] tables =
        [
            "service_zone_members", "leave_requests", "absences", "qualifications", "outside_availabilities",
            "outside_certificates", "outside_people",
        ];
        foreach (var table in tables)
        {
            Assert.Equal(0L, await left.ExecuteAsync(
                $"SELECT count(*) FROM org.{table} WHERE tenant_id = $1", left.Id));
        }

        // Of the entries that an outside system sent, only the one about somebody else is left.
        Assert.Equal("C-2", await left.ExecuteAsync(
            "SELECT string_agg(external_key, ',') FROM org.inbox_events WHERE tenant_id = $1", left.Id));

        // The document goes too, first the record and then the content.
        Assert.Equal(0L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.files WHERE tenant_id = $1 AND purpose = 'Qualification'", left.Id));
        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = 'file.deleted'", left.Id));
    }

    [Fact]
    public async Task ClearingTakesThePersonOutOfCallsAndForgetsWhereTheyWere()
    {
        const string Phone = "+12025550143";
        const string Other = "+12025550144";
        await left.ExecuteAsync(
            "UPDATE identity.users SET phone_number = $1, phone_number_confirmed = true WHERE email = $2", Phone, email);
        var member = await leftAdmin.MemberAsync(email);
        var first = await CreateWorkAsync(member);
        var second = await CreateWorkAsync(member);
        await left.ExecuteAsync(
            "INSERT INTO org.service_calls (id, tenant_id, work_order_id, channel, caller_name, caller_phone, created_by, "
            + "created_at) SELECT gen_random_uuid(), tenant_id, id, 'Phone', 'Robin Reed', "
            + "CASE WHEN id = $2 THEN $3 ELSE $4 END, created_by, now() FROM org.work_orders WHERE tenant_id = $1",
            left.Id, first, Phone, Other);
        await left.ExecuteAsync(
            "WITH shift AS (INSERT INTO org.shifts (id, tenant_id, facility_id, name, start_minute, end_minute, weekdays, "
            + "is_active, created_at, version) VALUES (gen_random_uuid(), $1, $2, 'Day', 480, 960, ARRAY[1], true, now(), 1) "
            + "RETURNING tenant_id, id), "
            + "booking AS (INSERT INTO org.bookings (id, tenant_id, work_order_id, membership_id, shift_id, shift_on, "
            + "starts_at, ends_at, is_automatic, created_by, created_at, version) SELECT gen_random_uuid(), "
            + "shift.tenant_id, $3, $4, shift.id, current_date, now(), now() + interval '1 hour', false, "
            + "gen_random_uuid(), now(), 1 FROM shift RETURNING tenant_id, id), "
            + "visit AS (INSERT INTO org.visits (id, tenant_id, booking_id, arrived_at, created_by, created_at, version) "
            + "SELECT gen_random_uuid(), tenant_id, id, now() - interval '1 hour', gen_random_uuid(), now(), 1 FROM booking "
            + "RETURNING tenant_id, id) "
            + "INSERT INTO org.visit_positions (tenant_id, visit_id, step, latitude, longitude, measured_at) "
            + "SELECT tenant_id, id, 'Arrive', 52.5, 13.4, now() FROM visit",
            left.Id, left.FacilityId, first, member);
        var person = await OpenAsync(left, email);
        var request = await AskAsync(person);
        await SendAsync(person, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal(0L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.visit_positions WHERE tenant_id = $1", left.Id));
        // The visit was still running. Nobody can write words about the person into it any more.
        var visit = (Guid)(await left.ExecuteAsync(
            "SELECT id FROM org.visits WHERE tenant_id = $1 AND closing = 'AccessLost' AND close_reason IS NULL "
            + "AND finished_at IS NULL AND version = 2", left.Id))!;
        var late = await leftAdmin.PostAsync($"visits/{visit}/close", new { version = 2, reason = "Went home ill." });
        Assert.Equal((HttpStatusCode.Conflict, "visit.is_closed"), late.Refusal);
        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.service_calls WHERE work_order_id = $1 AND caller_phone IS NULL "
            + "AND caller_name <> 'Robin Reed'", first));
        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.service_calls WHERE work_order_id = $1 AND caller_phone = $2 "
            + "AND caller_name = 'Robin Reed'", second, Other));
    }

    /// <summary>Where the person was goes, with the list of who looked. The look of the person at somebody else stays.</summary>
    [Fact]
    public async Task ClearingDeletesTheSharedPositionsOfThePerson()
    {
        var member = await leftAdmin.MemberAsync(email);
        var other = await leftAdmin.MemberAsync(left.AdminEmail);
        await left.ExecuteAsync(
            "WITH policy AS (INSERT INTO org.sharing_policies (tenant_id, number, purpose, audience, sampling_seconds, "
            + "retention_hours, decided_at) VALUES ($1, 1, 'P', 'Site', 60, 24, now()) "
            + "RETURNING number), "
            + "shift AS (INSERT INTO org.shifts (id, tenant_id, facility_id, name, start_minute, end_minute, weekdays, "
            + "is_active, created_at, version) VALUES (gen_random_uuid(), $1, $2, 'Day', 480, 960, ARRAY[1], true, now(), 1) "
            + "RETURNING id), "
            + "session AS (INSERT INTO org.sharing_sessions (tenant_id, id, membership_id, facility_id, shift_id, shift_on, "
            + "ends_at, sign_in_id, policy_number, consented_at, started_at, active_since) "
            + "SELECT $1, gen_random_uuid(), who, $2, shift.id, current_date, now() + interval '1 hour', "
            + "gen_random_uuid(), policy.number, now(), now(), now() FROM policy, shift, unnest(ARRAY[$3, $4]) who "
            + "RETURNING id, membership_id), "
            + "look AS (INSERT INTO org.sharing_looks (tenant_id, session_id, viewer_id, slot_start, first_at, last_at, count) "
            + "SELECT $1, id, CASE WHEN membership_id = $3 THEN $4 ELSE $3 END, now(), now(), now(), 1 FROM session) "
            + "INSERT INTO org.sharing_points (tenant_id, session_id, measured_at, latitude, longitude, accuracy_meters, "
            + "received_at, keep_until) SELECT $1, id, now(), 52.5, 13.4, 10, now(), now() + interval '1 day' FROM session",
            left.Id, left.FacilityId, member, other);
        var person = await OpenAsync(left, email);
        var request = await AskAsync(person);
        await SendAsync(person, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        foreach (var table in new[] { "sharing_sessions", "sharing_points", "sharing_looks" })
        {
            Assert.Equal(1L, await left.ExecuteAsync($"SELECT count(*) FROM org.{table} WHERE tenant_id = $1", left.Id));
        }

        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.sharing_looks l JOIN org.sharing_sessions s ON s.id = l.session_id "
            + "WHERE s.membership_id = $1 AND l.viewer_id = $2", other, member));
    }

    /// <summary>What a person let be explained goes with the person. An accepted note stays, like a comment.</summary>
    [Fact]
    public async Task ClearingDeletesTheExplanationsThatNobodyAccepted()
    {
        await left.ExecuteAsync(
            "INSERT INTO org.analysis_runs (tenant_id, id, kind, report, language, read_at, source_ids, work_ids, procedure_ids, "
            + "is_origin_known, digest, facts, unanswered, state, prompt_version, explanations, text, decision, "
            + "decided_by, decided_at, created_by, created_at, version) SELECT $1, gen_random_uuid(), 'Report', '{\"id\":\"R01\"}', 'en', now(), ARRAY[]::uuid[], "
            + "ARRAY[]::uuid[], ARRAY[]::uuid[], true, '\\x00', '[]', '[]', 'Done', 1, '[]', 'The filter is old.', decision, "
            + "CASE WHEN decision = 'Accepted' THEN users.id END, CASE WHEN decision = 'Accepted' THEN now() END, users.id, now(), 1 "
            + "FROM identity.users, unnest(ARRAY['Open', 'Accepted']) decision WHERE users.email IN ($2, $3)",
            left.Id, email, left.AdminEmail);
        var person = await OpenAsync(left, email);
        var request = await AskAsync(person);
        await SendAsync(person, Leave, Proof);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(leftAdmin, request.Id, "approve", 1)).Status);

        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.analysis_runs WHERE tenant_id = $1 AND decision = 'Open'", left.Id));
        Assert.Equal(2L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.analysis_runs WHERE tenant_id = $1 AND decision = 'Accepted'", left.Id));
    }

    /// <summary>The ledger of stock is never rewritten. A movement stays, and says a neutral name instead of the person.</summary>
    [Fact]
    public async Task ClearingKeepsTheMovementsOfStockWithoutTheName()
    {
        await left.GrantAsync(await leftAdmin.MemberAsync(email), left.FacilityId, Role.StoreKeeper);
        var created = await leftAdmin.PostAsync("parts", new { sku = "BLT-8", name = "Bolt", unit = "Piece" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var part = created.Body.GetProperty("part").GetProperty("id").GetGuid();
        var store = await leftAdmin.PostAsync(
            "warehouses", new { facilityId = left.FacilityId, code = "MAIN", name = "Main store" });
        var bin = await leftAdmin.PostAsync($"warehouses/{store.Id}/bins", new { code = "A-1" });
        var browser = await OpenAsync(left, email);
        var received = await new OrganizationClient(browser, left).PostAsync(
            "stock/receive", new { partId = part, binId = bin.Id, quantity = 5, reason = "First delivery." });
        Assert.Equal(HttpStatusCode.OK, received.Status);
        var request = await AskAsync(browser);
        await SendAsync(browser, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        var line = Assert.Single(ItemsOf(await leftAdmin.ReadAsync("stock/movements")));
        Assert.StartsWith("#", Text(line, "movedBy"), StringComparison.Ordinal);
        Assert.Equal(
            (Text(approved.Body, "displayName"), "First delivery."), (Text(line, "movedBy"), Text(line, "reason")));
    }

    /// <summary>A reason may name an illness. The visit stays closed by a planner, and the visits of others keep theirs.</summary>
    [Fact]
    public async Task ClearingTakesTheWordsOutOfTheVisitsOfThePerson()
    {
        const string Insert =
            "WITH shift AS (INSERT INTO org.shifts (id, tenant_id, facility_id, name, start_minute, end_minute, weekdays, "
            + "is_active, created_at, version) VALUES (gen_random_uuid(), $1, $2, $5, 480, 960, ARRAY[1], true, now(), 1) "
            + "RETURNING tenant_id, id), "
            + "booking AS (INSERT INTO org.bookings (id, tenant_id, work_order_id, membership_id, shift_id, shift_on, "
            + "starts_at, ends_at, is_automatic, created_by, created_at, released_at, version) SELECT gen_random_uuid(), "
            + "shift.tenant_id, $3, $4, shift.id, current_date, now(), now() + interval '1 hour', false, "
            + "gen_random_uuid(), now(), now(), 1 FROM shift RETURNING tenant_id, id) "
            + "INSERT INTO org.visits (id, tenant_id, booking_id, arrived_at, note, closed_at, closed_by, closing, "
            + "close_reason, created_by, created_at, version) SELECT gen_random_uuid(), booking.tenant_id, booking.id, "
            + "now(), 'Felt dizzy.', now(), users.id, 'ByPlanner', 'Went home ill.', users.id, now(), 1 "
            + "FROM booking, identity.users WHERE users.email = $6";
        var member = await leftAdmin.MemberAsync(email);
        var other = await leftAdmin.MemberAsync(left.AdminEmail);
        foreach (var (person, name) in new[] { (member, "Day"), (other, "Late") })
        {
            await left.ExecuteAsync(
                Insert, left.Id, left.FacilityId, await CreateWorkAsync(member), person, name, email);
        }

        var browser = await OpenAsync(left, email);
        var request = await AskAsync(browser);
        await SendAsync(browser, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        const string Count =
            "SELECT count(*) FROM org.visits JOIN org.bookings ON bookings.id = visits.booking_id "
            + "WHERE bookings.membership_id = $1 AND visits.closing = 'ByPlanner' AND visits.close_reason ";
        Assert.Equal(1L, await left.ExecuteAsync($"{Count} LIKE '#%' AND visits.note LIKE '#%'", member));
        Assert.Equal(
            1L, await left.ExecuteAsync($"{Count} = 'Went home ill.' AND visits.note = 'Felt dizzy.'", other));
    }

    /// <summary>The words of a handover are cleared for the person who gave the work away and for the one who got it.</summary>
    [Fact]
    public async Task ClearingTakesTheWordsOutOfTheHandoversOfThePerson()
    {
        const string Insert =
            "WITH shift AS (INSERT INTO org.shifts (id, tenant_id, facility_id, name, start_minute, end_minute, weekdays, "
            + "is_active, created_at, version) VALUES (gen_random_uuid(), $1, $2, $6, 480, 960, ARRAY[1], true, now(), 1) "
            + "RETURNING tenant_id, id), "
            + "bookings AS (INSERT INTO org.bookings (id, tenant_id, work_order_id, membership_id, shift_id, shift_on, "
            + "starts_at, ends_at, is_automatic, created_by, created_at, released_at, version) SELECT gen_random_uuid(), "
            + "shift.tenant_id, $3, people.id, shift.id, current_date, now(), now() + interval '1 hour', false, "
            + "gen_random_uuid(), now(), now(), 1 FROM shift, (VALUES ($4), ($5)) AS people (id) "
            + "RETURNING tenant_id, id) "
            + "INSERT INTO org.shift_handovers (id, tenant_id, work_order_id, from_booking_id, to_booking_id, "
            + "from_membership_id, to_membership_id, reason, note, created_by, created_at) SELECT gen_random_uuid(), "
            + "$1, $3, min(id::text)::uuid, max(id::text)::uuid, $4, $5, 'Went home ill.', "
            + "CASE WHEN $6 = 'Second' THEN NULL ELSE 'Felt dizzy.' END, gen_random_uuid(), now() FROM bookings";
        var member = await leftAdmin.MemberAsync(email);
        var other = await leftAdmin.MemberAsync(left.AdminEmail);
        foreach (var (from, to, name) in new[]
        {
            (member, other, "First"), (other, member, "Second"), (other, other, "Third"),
        })
        {
            await left.ExecuteAsync(
                Insert, left.Id, left.FacilityId, await CreateWorkAsync(member), from, to, name);
        }

        var browser = await OpenAsync(left, email);
        var request = await AskAsync(browser);
        await SendAsync(browser, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        const string Count = "SELECT count(*) FROM org.shift_handovers WHERE ";
        Assert.Equal(
            1L, await left.ExecuteAsync($"{Count} from_membership_id = $1 AND reason LIKE '#%' AND note LIKE '#%'", member));
        Assert.Equal(
            1L, await left.ExecuteAsync($"{Count} to_membership_id = $1 AND reason LIKE '#%' AND note IS NULL", member));
        Assert.Equal(1L, await left.ExecuteAsync(
            $"{Count} from_membership_id = $1 AND to_membership_id = $1 AND reason = 'Went home ill.' "
            + "AND note = 'Felt dizzy.'", other));
    }

    /// <summary>The words of a request for support go with the person who asked. Those of somebody else stay.</summary>
    [Fact]
    public async Task ClearingTakesTheWordsOutOfTheSupportRequestsOfThePerson()
    {
        const string Insert =
            "INSERT INTO org.work_support_requests (id, tenant_id, work_order_id, kind, membership_id, attempted, need, "
            + "state, created_at, decided_at, decided_by, decision_note) VALUES (gen_random_uuid(), $1, $2, 'Support', "
            + "$3, 'My back hurts.', 'A strong person.', 'Refused', now(), now(), gen_random_uuid(), 'Rest today.')";
        var member = await leftAdmin.MemberAsync(email);
        var other = await leftAdmin.MemberAsync(left.AdminEmail);
        foreach (var person in new[] { member, other })
        {
            await left.ExecuteAsync(Insert, left.Id, await CreateWorkAsync(member), person);
        }

        var browser = await OpenAsync(left, email);
        var request = await AskAsync(browser);
        await SendAsync(browser, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        const string Count = "SELECT count(*) FROM org.work_support_requests WHERE membership_id = $1 AND ";
        Assert.Equal(1L, await left.ExecuteAsync(
            $"{Count} attempted LIKE '#%' AND need LIKE '#%' AND decision_note LIKE '#%'", member));
        Assert.Equal(1L, await left.ExecuteAsync(
            $"{Count} attempted = 'My back hurts.' AND need = 'A strong person.' AND decision_note = 'Rest today.'", other));
    }

    /// <summary>The note of the planner can speak about the person who got the work. The words of the asker stay.</summary>
    [Fact]
    public async Task ClearingTheReceiverOfAHandoverTakesTheNoteAndKeepsTheRequest()
    {
        var receiver = await leftAdmin.MemberAsync(email);
        var asker = await leftAdmin.MemberAsync(left.AdminEmail);
        foreach (var note in new object[] { "Is back from hospital.", DBNull.Value })
        {
            await left.ExecuteAsync(
                "INSERT INTO org.work_support_requests (id, tenant_id, work_order_id, kind, membership_id, to_membership_id, "
                + "attempted, need, state, created_at, decided_at, decided_by, decision_note) VALUES (gen_random_uuid(), $1, "
                + "$2, 'Handover', $3, $4, 'Two new seals.', 'A second person.', 'Approved', now(), now(), "
                + "gen_random_uuid(), $5::text)",
                left.Id, await CreateWorkAsync(receiver), asker, receiver, note);
        }

        var request = await AskAsync(await OpenAsync(left, email));
        await SendAsync(browsers[^1], Leave, Proof);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(leftAdmin, request.Id, "approve", 1)).Status);
        const string Count = "SELECT count(*) FROM org.work_support_requests WHERE to_membership_id = $1 "
            + "AND attempted = 'Two new seals.' AND need = 'A second person.' AND ";
        Assert.Equal(1L, await left.ExecuteAsync($"{Count} decision_note LIKE '#%'", receiver));
        Assert.Equal(1L, await left.ExecuteAsync($"{Count} decision_note IS NULL", receiver));
    }

    /// <summary>A visitor stays in the list without the host, and the note of a shift goes with either of its people.</summary>
    [Fact]
    public async Task ClearingTakesTheHostOfVisitorsAndTheNotesOfTheShifts()
    {
        const string UserOf = "SELECT user_id FROM identity.memberships WHERE id = $1";
        var member = await left.ExecuteAsync(UserOf, await leftAdmin.MemberAsync(email));
        var other = await left.ExecuteAsync(UserOf, await leftAdmin.MemberAsync(left.AdminEmail));
        foreach (var host in new[] { member, other })
        {
            await left.ExecuteAsync(
                "INSERT INTO org.security_visitors (id, tenant_id, facility_id, name, host_user_id, arrived_at, recorded_by, "
                + "clear_at) VALUES (gen_random_uuid(), $1, $2, 'A visitor', $3, now(), $4, now() + interval '30 days')",
                left.Id, left.FacilityId, host!, other!);
        }

        foreach (var (from, to) in new[] { (member, other), (other, member), (other, Guid.NewGuid()) })
        {
            await left.ExecuteAsync(
                "INSERT INTO org.security_handovers (id, tenant_id, facility_id, shift, from_user_id, to_user_id, note, "
                + "created_at, withdrawn_at) VALUES (gen_random_uuid(), $1, $2, 'Night', $3, $4, 'Felt dizzy.', now(), now())",
                left.Id, left.FacilityId, from!, to!);
        }

        var request = await AskAsync(await OpenAsync(left, email));
        await SendAsync(browsers[^1], Leave, Proof);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(leftAdmin, request.Id, "approve", 1)).Status);
        const string Visitors = "SELECT count(*) FROM org.security_visitors WHERE tenant_id = $1 AND host_user_id ";
        Assert.Equal(1L, await left.ExecuteAsync($"{Visitors} IS NULL", left.Id));
        Assert.Equal(1L, await left.ExecuteAsync($"{Visitors} = $2", left.Id, other!));
        const string Notes = "SELECT count(*) FROM org.security_handovers WHERE tenant_id = $1 AND note ";
        Assert.Equal(2L, await left.ExecuteAsync($"{Notes} LIKE '#%'", left.Id));
        Assert.Equal(1L, await left.ExecuteAsync($"{Notes} = 'Felt dizzy.'", left.Id));
    }

    /// <summary>Whichever comes first, the words of the decision do not outlive the clearing.</summary>
    [Fact]
    public async Task ClearingAndDecidingAtTheSameTimeLeaveNoWords()
    {
        const string Words = "Rest at home with your back.";
        var work = await CreateWorkAsync(await leftAdmin.MemberAsync(email));
        var browser = await OpenAsync(left, email);
        var asked = await new OrganizationClient(browser, left).PostAsync(
            $"work-orders/{work}/support-requests", new { kind = "Support", attempted = "My back hurts.", need = "Help." });
        Assert.Equal(HttpStatusCode.Created, asked.Status);
        var request = await AskAsync(browser);
        await SendAsync(browser, Leave, Proof);

        var answers = await Task.WhenAll(
            DecideAsync(leftAdmin, request.Id, "approve", 1),
            leftAdmin.PostAsync($"work-orders/{work}/support-requests/{asked.Id}/refuse", new { note = Words }));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.work_support_requests WHERE id = $1 AND attempted LIKE '#%' AND need LIKE '#%' "
            + "AND decision_note LIKE '#%'", asked.Id));
    }

    /// <summary>The time is over, nobody arrived, and nobody gave it back before the person was cleared.</summary>
    [Fact]
    public async Task ClearingLeavesNoOldBookingToHandOver()
    {
        var member = await leftAdmin.MemberAsync(email);
        var other = await leftAdmin.MemberAsync(left.AdminEmail);
        var booking = (Guid)(await left.ExecuteAsync(
            "WITH shift AS (INSERT INTO org.shifts (id, tenant_id, facility_id, name, start_minute, end_minute, weekdays, "
            + "is_active, created_at, version) VALUES (gen_random_uuid(), $1, $2, 'Day', 480, 960, ARRAY[1], true, now(), 1) "
            + "RETURNING tenant_id, id) "
            + "INSERT INTO org.bookings (id, tenant_id, work_order_id, membership_id, shift_id, shift_on, starts_at, "
            + "ends_at, is_automatic, created_by, created_at, version) SELECT gen_random_uuid(), tenant_id, $3, $4, id, "
            + "current_date - 2, now() - interval '2 days', now() - interval '47 hours', false, gen_random_uuid(), now(), 1 "
            + "FROM shift RETURNING id",
            left.Id, left.FacilityId, await CreateWorkAsync(member), member))!;
        var browser = await OpenAsync(left, email);
        var request = await AskAsync(browser);
        await SendAsync(browser, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.bookings WHERE id = $1 AND released_at IS NOT NULL AND version = 2", booking));
        foreach (var version in new[] { 1, 2 })
        {
            var late = await leftAdmin.PostAsync($"bookings/{booking}/handover", new
            {
                version,
                membershipId = other,
                startsAt = DateTimeOffset.UtcNow.AddDays(1),
                reason = "Went home ill.",
                note = "Felt dizzy.",
            });
            Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), late.Refusal);
        }

        Assert.Equal(0L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.shift_handovers WHERE tenant_id = $1", left.Id));
    }

    [Fact]
    public async Task AFileOfPeopleThatWaitsForItsConfirmationForgetsThePerson()
    {
        const string Kept =
            "SELECT count(*) FROM org.import_rows WHERE tenant_id = $1 AND upper(data::text) LIKE '%' || upper($2) || '%'";
        var newcomer = $"new@{left.Slug}.test";
        var imports = new ImportClient(browsers[0], left);
        var preview = await imports.PreviewAsync(
            "People", $"email,facilityCode,role\n{email.ToUpperInvariant()},HQ,Planner\n{newcomer},HQ,Planner");
        Assert.Equal((1, 0, 1), ImportClient.CountsOf(preview));
        Assert.Equal(1L, await left.ExecuteAsync(Kept, left.Id, email));
        var person = await OpenAsync(left, email);
        var request = await AskAsync(person);
        await SendAsync(person, Leave, Proof);

        var approved = await DecideAsync(leftAdmin, request.Id, "approve", 1);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal(0L, await left.ExecuteAsync(Kept, left.Id, email));
        Assert.Equal(1L, await left.ExecuteAsync(Kept, left.Id, newcomer));
        Assert.Equal((HttpStatusCode.Conflict, "import.outdated"), (await imports.ApplyAsync(preview)).Refusal);
    }

    [Fact]
    public async Task ClearingEmptiesTheMeasuredPlaceAndKeepsItsOutcome()
    {
        var person = await OpenAsync(left, email);
        var work = await CreateWorkAsync(await leftAdmin.MemberAsync(email));
        await left.ExecuteAsync(
            "WITH version AS (INSERT INTO org.field_rule_versions (tenant_id, id, work_type_id, number, definition, "
            + "published_by, published_at) SELECT tenant_id, gen_random_uuid(), work_type_id, 1, '[]', gen_random_uuid(), "
            + "now() FROM org.work_orders WHERE id = $1 RETURNING tenant_id, id) "
            + "INSERT INTO org.place_checks (tenant_id, id, work_order_id, field_rule_version_id, condition_id, target_id, "
            + "checked_by, checked_at, measured_at, accuracy_meters, distance_meters, radius_meters, outcome, keep_until) "
            + "SELECT version.tenant_id, gen_random_uuid(), $1, version.id, gen_random_uuid(), gen_random_uuid(), users.id, "
            + "now(), now(), 10, 100, 300, 'Inside', now() + interval '1 year' FROM version, identity.users WHERE users.email = $2",
            work, email);
        var request = await AskAsync(person);
        await leftAdmin.PostAsync($"{Admin}/{request.Id}/approve", new { reason = "Because.", version = 1 });

        await SendAsync(person, Leave, Proof);

        Assert.Equal(1L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.place_checks WHERE work_order_id = $1 AND outcome = 'Inside' "
            + "AND measured_at IS NULL AND accuracy_meters IS NULL AND distance_meters IS NULL", work));
    }

    [Fact]
    public async Task ClearingRemovesTheTranslationsOfWhatThePersonWrote()
    {
        var person = await OpenAsync(left, email);
        var commented = await CreateWorkAsync(await leftAdmin.MemberAsync(email));
        var untouched = await CreateWorkAsync(await leftAdmin.AddMemberAsync("next", Role.Technician));
        await left.ExecuteAsync(
            "INSERT INTO org.work_order_comments (tenant_id, id, work_order_id, author_id, text, mentioned_ids, created_at) "
            + "SELECT $1, gen_random_uuid(), $2, id, 'Call me at home.', '{}', now() FROM identity.users WHERE email = $3",
            left.Id, commented, email);
        await StoreTranslationsAsync();
        Assert.Equal(5L, await CountTranslationsAsync());

        await ClearAsync(person);

        // The person had no part in the other work.
        Assert.Equal(2L, await CountTranslationsAsync());
        Assert.Equal(2L, await left.ExecuteAsync(
            "SELECT count(*) FROM org.translations WHERE source_id = $1", untouched));
    }

    [Fact]
    public async Task ClearingRemovesTheTranslationsOfAnEarlierRound()
    {
        var person = await OpenAsync(left, email);
        var work = await CreateWorkAsync(await leftAdmin.MemberAsync(email));
        var first = new OrganizationClient(person, left);
        await StepAsync(first, work, "start");
        await StepAsync(first, work, "submit", solution: "I used my own key.");
        await StepAsync(leftAdmin, work, "return", reason: "It still leaks.");
        var next = await leftAdmin.AddMemberAsync("next", Role.Technician);
        await left.ExecuteAsync("UPDATE org.work_orders SET assignee_id = $2 WHERE id = $1", work, next);
        var second = new OrganizationClient(
            await OpenAsync(left, (string)(await left.ExecuteAsync(
                "SELECT u.email FROM identity.users u JOIN identity.memberships m ON m.user_id = u.id WHERE m.id = $1", next))!),
            left);
        await StepAsync(second, work, "submit", solution: "New seal.");
        await StoreTranslationsAsync();
        Assert.Equal(2L, await CountTranslationsAsync());

        await ClearAsync(person);

        Assert.Equal(0L, await CountTranslationsAsync());
    }

    [Theory]
    [InlineData(Leave)]
    [InlineData(Close)]
    public async Task TheLastAdministratorStays(string path)
    {
        var before = await left.ExecuteAsync(PersonRows, left.AdminEmail);

        var refused = await SendAsync(browsers[0], path, Proof);

        Assert.Equal((HttpStatusCode.Conflict, "member.last_admin"), refused.Refusal);
        Assert.Equal(before, await left.ExecuteAsync(PersonRows, left.AdminEmail));
        Assert.NotNull(browsers[0].SessionKey);
    }

    [Fact]
    public async Task ClosingIsRefusedAsAWholeWhenOneOrganizationNeedsThePerson()
    {
        await right.AddMemberAsync(left.AdminEmail, Role.Requester);

        var refused = await SendAsync(await OpenAsync(right, left.AdminEmail), Close, Proof);

        Assert.Equal((HttpStatusCode.Conflict, "member.last_admin"), refused.Refusal);
        Assert.Equal(1L, await right.ExecuteAsync(
            "SELECT count(*) FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
            + "WHERE m.tenant_id = $1 AND u.email = $2 AND m.is_active", right.Id, left.AdminEmail));
    }

    [Fact]
    public async Task ClosingEndsEveryAccessAndKeepsTheDataUntilItIsDecided()
    {
        var person = await OpenAsync(left, email);
        var elsewhere = await OpenAsync(right, email);
        var member = await rightAdmin.MemberAsync(email);
        var (first, second) = ((await AskAsync(person)).Id, (await AskAsync(elsewhere)).Id);

        var closed = await SendAsync(person, Close, Proof);

        Assert.Equal(HttpStatusCode.NoContent, closed.Status);
        Assert.Equal((false, false), (await IsActiveAsync(left), await IsActiveAsync(right)));
        using var ended = await elsewhere.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
        using var signIn = await person.SignInAsync(right.Slug, email, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, signIn.StatusCode);
        Assert.Equal(email, Text(Assert.Single(await ListAsync(rightAdmin)), "displayName"));
        var back = await rightAdmin.PostAsync(
            $"members/{member}/activate", new { version = await VersionAsync(right, member) });
        Assert.Equal((HttpStatusCode.Conflict, "member.cannot_reopen"), back.Refusal);

        await DecideAsync(leftAdmin, first, "approve", 1);
        Assert.Equal(1L, await CountAccountsAsync(email));
        Assert.Equal(
            "Account Pending AccountInUse", FieldsOf(Assert.Single(await ListAsync(leftAdmin))).ElementAt(2));
        await DecideAsync(rightAdmin, second, "approve", 1);

        Assert.Equal(0L, await CountAccountsAsync(email));
        Assert.Equal("Account Cleared ", FieldsOf(Assert.Single(await ListAsync(leftAdmin))).ElementAt(2));
    }

    [Fact]
    public async Task ClosingWithdrawsTheRequestsToJoinOtherOrganizations()
    {
        var person = await OpenAsync(left, email);
        var (third, admin) = await OpenThirdAsync();
        var earlier = await AskToJoinAsync(admin, third, person);
        await admin.PostAsync($"join-requests/{earlier}/reject", new { version = 1 });
        var open = await AskToJoinAsync(admin, third, person);

        var closed = await SendAsync(person, Close, Proof);

        Assert.Equal(HttpStatusCode.NoContent, closed.Status);
        var rows = ItemsOf(await admin.ReadAsync("join-requests"));
        Assert.Equal(["Rejected", "Withdrawn"], rows.Select(row => Text(row, "status")).Order());
        Assert.All(rows, row => Assert.Equal(
            ($"#{row.GetProperty("id").GetString()![^8..]}", Text(row, "email")),
            (Text(row, "displayName"), Text(row, "displayName"))));
        Assert.Equal(1L, await CountAuditAsync(third, "join_request.withdrawn"));
        var version = rows.Single(row => Text(row, "id") == $"{open}").GetProperty("version").GetInt32();
        var late = await admin.PostAsync($"join-requests/{open}/approve", new { version });
        Assert.Equal((HttpStatusCode.Conflict, "join.closed"), late.Refusal);

        // The database refuses it alone, even if the request were open again.
        await third.ExecuteAsync("UPDATE identity.join_requests SET status = 'Pending' WHERE id = $1", open);
        var forced = await admin.PostAsync($"join-requests/{open}/approve", new { version });
        Assert.Equal((HttpStatusCode.Conflict, "join.closed"), forced.Refusal);
        Assert.Equal(0L, await CountAccessAsync());
    }

    [Fact]
    public async Task ApprovingAndClosingAtTheSameTimeLeaveNoAccess()
    {
        var person = await OpenAsync(left, email);
        var (third, admin) = await OpenThirdAsync();
        var request = await AskToJoinAsync(admin, third, person);
        await using var held = await HeldOrganization.HoldAsync(database, third);

        var approving = admin.PostAsync($"join-requests/{request}/approve", new { version = 1 });
        var closing = SendAsync(person, Close, Proof);
        await held.CommitWhenBlockedAsync();
        var (approved, closed) = (await approving, await closing);

        Assert.Equal(HttpStatusCode.NoContent, closed.Status);
        Assert.Contains(approved.Status, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
        Assert.Equal(0L, await CountAccessAsync());
        Assert.Equal(0L, await third.ExecuteAsync(
            "SELECT count(*) FROM identity.join_requests WHERE tenant_id = $1 "
            + "AND (status = 'Pending' OR email = $2 OR display_name = $2)", third.Id, email));
    }

    [Fact]
    public async Task AnApprovalWaitsForAnAccountThatIsBeingClosed()
    {
        var person = await OpenAsync(left, email);
        var (third, admin) = await OpenThirdAsync();
        var request = await AskToJoinAsync(admin, third, person);
        await using var held = await HeldOrganization.HoldClosingAccountAsync(database, third, email);

        var approving = admin.PostAsync($"join-requests/{request}/approve", new { version = 1 });
        await held.CommitWhenBlockedAsync();

        Assert.Equal((HttpStatusCode.Conflict, "join.closed"), (await approving).Refusal);
        Assert.Equal(0L, await third.ExecuteAsync(
            "SELECT count(*) FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
            + "WHERE m.tenant_id = $1 AND u.email = $2", third.Id, email));
    }

    [Fact]
    public async Task TwoOrganizationsCanClearAtTheSameTime()
    {
        var person = await OpenAsync(left, email);
        var (first, second) = ((await AskAsync(person)).Id, (await AskAsync(await OpenAsync(right, email))).Id);
        await SendAsync(person, Close, Proof);

        var answers = await Task.WhenAll(
            DecideAsync(leftAdmin, first, "approve", 1), DecideAsync(rightAdmin, second, "approve", 1));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal(0L, await CountAccountsAsync(email));
    }

    [Fact]
    public async Task ARightThatEndsWhileTheDecisionWaitsNoLongerCounts()
    {
        var second = $"second@{left.Slug}.test";
        await left.AddMemberAsync(second, Role.OrgAdmin);
        var client = new OrganizationClient(await OpenAsync(left, second), left);
        var request = await AskAsync(await OpenAsync(left, email));
        await using var held = await HeldOrganization.HoldAsync(database, left);

        var decision = DecideAsync(client, request.Id, "approve", 1);
        await held.EndRolesAsync(second);

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await decision).Refusal);
        Assert.Equal("Open", Text(Assert.Single(await ListAsync(leftAdmin)), "status"));
    }

    [Fact]
    public async Task TheOrganizationWritesItsOwnTextAboutKeepingData()
    {
        var settings = await leftAdmin.ReadAsync("settings");
        var change = new
        {
            name = Text(settings, "name"),
            defaultLocale = Text(settings, "defaultLocale"),
            timeZone = Text(settings, "timeZone"),
            personalDataNote = " We answer within a month. ",
            version = settings.GetProperty("version").GetInt32(),
        };

        var saved = await leftAdmin.PutAsync("settings", change);
        var tooLong = await leftAdmin.PutAsync(
            "settings", change with { personalDataNote = new string('a', 2001), version = saved.Version });
        var person = new OrganizationClient(await OpenAsync(left, email), left);
        var older = await leftAdmin.PutAsync("settings", new
        {
            change.name,
            change.defaultLocale,
            change.timeZone,
            version = saved.Version,
        });
        var kept = Text(await person.ReadAsync("settings"), "personalDataNote");
        var removed = await leftAdmin.PutAsync(
            "settings", change with { personalDataNote = " ", version = older.Version });

        Assert.Equal(JsonValueKind.Null, settings.GetProperty("personalDataNote").ValueKind);
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.Equal(["personalDataNote"], tooLong.Fields);
        Assert.Equal("We answer within a month.", Text(saved.Body, "personalDataNote"));
        Assert.Equal((HttpStatusCode.OK, "We answer within a month."), (older.Status, kept));
        Assert.Equal(JsonValueKind.Null, removed.Body.GetProperty("personalDataNote").ValueKind);
        Assert.Equal(
            JsonValueKind.Null, (await rightAdmin.ReadAsync("settings")).GetProperty("personalDataNote").ValueKind);
    }

    [Fact]
    public async Task TheMailSaysThatThereIsAnAnswerAndNotWhich()
    {
        using var worker = WorkerHost.Build([.. database.WorkerSettings.Concat(mail.Settings)
            .Append(new("DataProtection:KeysPath", keys)).Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        var request = await AskAsync(await OpenAsync(left, email));

        await DecideAsync(leftAdmin, request.Id, "reject", 1);
        var message = Assert.Single(await mail.WaitAsync(email, 1));

        Assert.DoesNotContain("Because.", message.Text, StringComparison.Ordinal);
        Assert.Contains("ProteoFM", message.Text, StringComparison.Ordinal);
        await worker.StopAsync(Token);
    }

    private static string? Text(JsonElement row, string name) => row.GetProperty(name).GetString();

    private static IReadOnlyList<JsonElement> ItemsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray()];

    private static IEnumerable<string> FieldsOf(JsonElement request) => request.GetProperty("fields").EnumerateArray()
        .Select(item => $"{Text(item, "field")} {Text(item, "state")} {Text(item, "reason")}");

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(OrganizationClient admin) =>
        ItemsOf(await admin.ReadAsync(Admin));

    private static async Task<IReadOnlyList<JsonElement>> ListOwnAsync(BrowserClient person) =>
        ItemsOf(await person.GetJsonAsync(Requests));

    private static Task<Answer> SendAsync(BrowserClient browser, string path, object body, string? key = null) =>
        OrganizationClient.AnswerAsync(browser.PostAsync(path, body, key));

    private static Task<Answer> AskAsync(BrowserClient person) =>
        SendAsync(person, Requests, new { kind = "Deletion", confirmation = Proof });

    private static Task<Answer> DecideAsync(OrganizationClient admin, Guid id, string decision, int version) =>
        admin.PostAsync($"{Admin}/{id}/{decision}", new { reason = "Because.", version });

    private static async Task<long> CountAuditAsync(TestOrganization organization, string action) =>
        (long)(await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = $2",
            organization.Id, action))!;

    private static async Task<long> CountEventsAsync(TestOrganization organization) =>
        (long)(await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = 'personal_data.decided'",
            organization.Id))!;

    private static async Task<int> VersionAsync(TestOrganization organization, Guid member) =>
        (int)(await organization.ExecuteAsync("SELECT version FROM identity.memberships WHERE id = $1", member))!;

    private async Task<BrowserClient> OpenAsync(TestOrganization organization, string? who = null)
    {
        var browser = await api.SignInAsync(organization, who);
        browsers.Add(browser);
        return browser;
    }

    private async Task<(TestOrganization Organization, OrganizationClient Admin)> OpenThirdAsync()
    {
        var third = await TestOrganization.CreateAsync(database);
        return (third, new OrganizationClient(await OpenAsync(third), third));
    }

    private static async Task<Guid> AskToJoinAsync(
        OrganizationClient admin, TestOrganization organization, BrowserClient person)
    {
        var link = await admin.PostAsync(
            "join-links", new { facilityId = organization.FacilityId, role = "Requester", validDays = 7, maxUses = 10 });
        var code = Text(link.Body, "address")!.Split("/join#code=")[1];
        var asked = await SendAsync(person, "/api/v1/join/request", new { code });
        Assert.Equal(HttpStatusCode.NoContent, asked.Status);
        return ItemsOf(await admin.ReadAsync("join-requests?status=Pending"))[0].GetProperty("id").GetGuid();
    }

    private async Task<long> CountAccessAsync() => (long)(await left.ExecuteAsync(
        "SELECT count(*) FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
        + "WHERE u.email = $1 AND m.is_active", email))!;

    private async Task<JsonElement?> FindMemberAsync(OrganizationClient admin)
    {
        var found = ItemsOf(await admin.ReadAsync($"members?search={Uri.EscapeDataString(email)}"));
        return found.Count == 0 ? null : Assert.Single(found);
    }

    private async Task<bool> IsActiveAsync(TestOrganization organization) => (bool)(await organization.ExecuteAsync(
        "SELECT m.is_active FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
        + "WHERE m.tenant_id = $1 AND u.email = $2", organization.Id, email))!;

    private async Task<long> CountAccountsAsync(string address) => (long)(await left.ExecuteAsync(
        "SELECT count(*) FROM identity.users WHERE $1 IN (email, display_name, user_name, normalized_email) "
        + "OR upper($1) IN (normalized_email, normalized_user_name)", address))!;

    private async Task ClearAsync(BrowserClient person)
    {
        var request = await AskAsync(person);
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(leftAdmin, request.Id, "approve", 1)).Status);
        await SendAsync(person, Leave, Proof);
        Assert.Equal(1L, await CountAuditAsync(left, "personal_data.cleared"));
    }

    private async Task StepAsync(
        OrganizationClient who, Guid work, string action, string? solution = null, string? reason = null)
    {
        var version = await left.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", work);
        object body = (solution, reason) switch
        {
            ({ } text, _) => new { version, solution = text },
            (_, { } text) => new { version, reason = text },
            _ => new { version },
        };
        var answer = await who.PostAsync($"work-orders/{work}/{action}", body);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{action}: {answer.Status} {answer.Body}");
    }

    /// <summary>One that waits for the worker for all work, its report and its comments.</summary>
    private Task<object?> StoreTranslationsAsync() => left.ExecuteAsync(
        "INSERT INTO org.translations (id, tenant_id, kind, source_id, part_id, source_hash, language, glossary_number, "
        + "state, created_at, version) SELECT gen_random_uuid(), $1, source.kind, source.id, source.id, "
        + "sha256('x'), 'en', 0, 'Waiting', now(), 1 FROM (SELECT 'Work' AS kind, id FROM org.work_orders WHERE tenant_id = $1 "
        + "UNION ALL SELECT 'Report', id FROM org.work_orders WHERE tenant_id = $1 "
        + "UNION ALL SELECT 'Comment', id FROM org.work_order_comments WHERE tenant_id = $1) AS source", left.Id);

    private async Task<long> CountTranslationsAsync() => (long)(await left.ExecuteAsync(
        "SELECT count(*) FROM org.translations WHERE tenant_id = $1", left.Id))!;

    private async Task<Guid> CreateWorkAsync(Guid assignee)
    {
        var type = await left.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", left.Id);
        var created = await leftAdmin.PostAsync("work-orders", new
        {
            facilityId = left.FacilityId,
            workTypeId = type,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assignment = new { assigneeId = assignee },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }
}
