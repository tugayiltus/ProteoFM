using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class OnboardingTests(DatabaseFixture database) : IDisposable
{
    private const string Nothing = "0 0 0 0 0";
    private const string One = "1 1 1 1 1";
    private static readonly (HttpStatusCode, string?) Invalid = (HttpStatusCode.BadRequest, "registration.invalid");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task AnInstallationIsClosedUntilItsOperatorOpensIt()
    {
        await using var api = new ApiHost(database, keys);
        using var guest = api.CreateBrowser();

        var status = await guest.GetJsonAsync("/api/v1/registration");
        var asked = await PostAsync(guest, "registration", new { email = "a@example.test", locale = "en" });
        var previewed = await PostAsync(guest, "registration/preview", new { code = "A" });
        var opened = await PostAsync(guest, "onboarding/organizations", new { name = "A" }, NewKey());

        Assert.False(status.GetProperty("isOpen").GetBoolean());
        Assert.All([asked, previewed, opened], answer =>
            Assert.Equal((HttpStatusCode.ServiceUnavailable, "onboarding.closed"), answer.Refusal));
    }

    [Fact]
    public async Task TheAnswerDoesNotTellWhetherAnAddressIsKnown()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var guest = api.CreateBrowser();

        var known = await PostAsync(guest, "registration", new { email = organization.AdminEmail, locale = "en" });
        var unknown = await PostAsync(guest, "registration", new { email = Address(), locale = "en" });
        var again = await PostAsync(guest, "registration", new { email = organization.AdminEmail, locale = "en" });
        var wrong = await PostAsync(guest, "registration", new { email = "nobody", locale = "xx" });

        Assert.All([known, unknown, again], answer => Assert.Equal(
            (HttpStatusCode.NoContent, JsonValueKind.Undefined), (answer.Status, answer.Body.ValueKind)));
        Assert.Equal(["email", "locale"], wrong.Fields.Order());
    }

    [Fact]
    public async Task ACodeWorksOnceAndNotAfterItsEnd()
    {
        await using var api = OpenHost();
        using var founder = new Founder(database, api.CreateBrowser(), Address());
        var code = await founder.CreateCodeAsync();

        var preview = await PostAsync(founder.Browser, "registration/preview", new { code });
        var weak = await founder.ConfirmAsync(code, "short");
        var both = await Task.WhenAll(founder.ConfirmAsync(code), founder.ConfirmAsync(code));
        var after = await founder.ConfirmAsync(code);
        using var late = new Founder(database, api.CreateBrowser(), Address());
        var expired = await late.ConfirmAsync(await late.CreateCodeAsync("2020-01-01"));

        Assert.Equal(founder.Email, preview.Body.GetProperty("email").GetString());
        Assert.False(preview.Body.GetProperty("hasAccount").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, weak.Status);
        Assert.Single(both, answer => answer.Status == HttpStatusCode.NoContent);
        Assert.Equal([Invalid, Invalid], [after.Refusal, expired.Refusal]);
        Assert.Equal(1L, await founder.ExecuteAsync(
            "SELECT count(*) FROM identity.users WHERE email = $1 AND email_confirmed AND locale = 'de'", founder.Email));
    }

    [Fact]
    public async Task ThePersonBehindAnExistingAccountProvesThePassword()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var founder = new Founder(database, api.CreateBrowser(), organization.AdminEmail);
        var code = await founder.CreateCodeAsync();

        var preview = await PostAsync(founder.Browser, "registration/preview", new { code });
        var wrong = await founder.ConfirmAsync(code, "not-the-pass-phrase");
        var failures = await founder.ExecuteAsync(
            "SELECT access_failed_count FROM identity.users WHERE email = $1", founder.Email);
        var right = await founder.ConfirmAsync(code, TestOrganization.Password);

        Assert.True(preview.Body.GetProperty("hasAccount").GetBoolean());
        Assert.Equal((HttpStatusCode.BadRequest, "auth.verification_failed"), wrong.Refusal);
        Assert.Equal(1, failures);
        Assert.Equal(HttpStatusCode.NoContent, right.Status);
        Assert.Equal("Admin", (await founder.ReadAsync()).GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task ASecondFactorIsAskedForToo()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        await organization.ExecuteAsync(
            "UPDATE identity.users SET two_factor_enabled = true WHERE email = $1", organization.AdminEmail);
        using var founder = new Founder(database, api.CreateBrowser(), organization.AdminEmail);
        var code = await founder.CreateCodeAsync();

        var missing = await founder.ConfirmAsync(code, TestOrganization.Password);
        var wrong = await founder.ConfirmAsync(code, TestOrganization.Password, mfaCode: "000000");

        Assert.Equal((HttpStatusCode.BadRequest, "auth.mfa_required"), missing.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "auth.mfa_invalid"), wrong.Refusal);
    }

    [Fact]
    public async Task ThereIsNothingBeforeTheAddressIsConfirmed()
    {
        await using var api = OpenHost();
        using var guest = new Founder(database, api.CreateBrowser(), Address());
        await guest.CreateCodeAsync();

        var opened = await guest.OpenAsync(NewKey());
        var read = await OrganizationClient.AnswerAsync(guest.Browser.GetAsync("/api/v1/onboarding"));

        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.address_required"), opened.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.address_required"), read.Refusal);
        Assert.Equal(Nothing, await guest.CountAsync());
    }

    [Fact]
    public async Task TheFounderGetsAReadyOrganizationAndNoOtherOne()
    {
        await using var api = OpenHost();
        var other = await TestOrganization.CreateAsync(database);
        using var founder = await Founder.RegisterAsync(database, api);

        var unusable = await OrganizationClient.AnswerAsync(founder.Browser.GetAsync("/api/v1/onboarding?attempt=a%00b"));
        var opened = await founder.OpenAsync(NewKey(), "Işık Tesis A.Ş.");
        var slug = opened.Body.GetProperty("slug").GetString()!;
        using var signIn = await founder.Browser.SignInAsync(slug, founder.Email, TestOrganization.Password);
        using var elsewhere = await founder.Browser.GetAsync($"/api/v1/orgs/{other.Id}/members");

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), unusable.Refusal);
        Assert.Equal(HttpStatusCode.Created, opened.Status);
        Assert.Matches("^isik-tesis-a-s-[a-z2-9]{8}$", slug);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, elsewhere.StatusCode);
        Assert.Equal(One, await founder.CountAsync());
        Assert.Equal("Offices Europe/Istanbul Main site Europe/Istanbul OrgAdmin true", await founder.ExecuteAsync(
            """
            SELECT concat_ws(' ', t.sector, t.time_zone, f.name, f.time_zone, r.role, m.is_emergency_admin::text)
            FROM platform.tenants t JOIN org.facilities f ON f.tenant_id = t.id
            JOIN identity.memberships m ON m.tenant_id = t.id
            JOIN identity.role_assignments r ON r.membership_id = m.id AND r.facility_id IS NULL WHERE t.id = $1
            """, opened.Id));

        // The same work types as in an organization of the operator.
        const string Types = "SELECT string_agg(key, ' ' ORDER BY key) FROM org.work_types WHERE tenant_id = $1";
        Assert.Equal(await other.ExecuteAsync(Types, other.Id), await founder.ExecuteAsync(Types, opened.Id));
        Assert.Equal(1L, await founder.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events a JOIN identity.users u ON u.id = a.actor_user_id "
            + "WHERE a.tenant_id = $1 AND a.action = 'tenant.created' AND u.email = $2", opened.Id, founder.Email));
    }

    [Fact]
    public async Task ARepeatAndTwoRequestsAtOnceOpenOneOrganization()
    {
        await using var api = OpenHost();
        using var founder = await Founder.RegisterAsync(database, api);
        var key = NewKey();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => founder.OpenAsync(key)));
        var later = await founder.OpenAsync(key);
        var reloaded = await founder.ReadAsync(key);
        var changed = await founder.OpenAsync(key, "Another name");
        var without = await founder.OpenAsync(null);

        Assert.All([.. answers, later], answer => Assert.Equal(
            (HttpStatusCode.Created, answers[0].Body.GetRawText()), (answer.Status, answer.Body.GetRawText())));
        Assert.Equal(answers[0].Id, reloaded.GetProperty("opened").GetProperty("id").GetGuid());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "idempotency.mismatch"), changed.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "idempotency.key_required"), without.Refusal);
        Assert.Equal(One, await founder.CountAsync());
    }

    [Fact]
    public async Task AnAttemptOfAnotherPersonShowsNothing()
    {
        await using var api = OpenHost();
        using var first = await Founder.RegisterAsync(database, api);
        using var second = await Founder.RegisterAsync(database, api);
        var key = NewKey();
        var opened = await first.OpenAsync(key);

        var seen = await second.ReadAsync(key);
        var own = await second.OpenAsync(key);

        Assert.Equal(JsonValueKind.Null, seen.GetProperty("opened").ValueKind);
        Assert.Equal(HttpStatusCode.Created, own.Status);
        Assert.NotEqual(opened.Id, own.Id);
    }

    [Fact]
    public async Task AFailureLeavesNothingBehindAndTheKeyStaysFree()
    {
        await using var api = OpenHost();
        using var founder = await Founder.RegisterAsync(database, api);
        var (key, site) = (NewKey(), $"Site {Guid.NewGuid():N}");
        var rule = $"refuse_{Guid.NewGuid():N}";

        // The trigger waits for the end of the transaction, when every row has been written.
        await founder.ExecuteAsync(
            $"""
            CREATE FUNCTION platform.{rule}() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'refused by the test'; END $$;
            CREATE CONSTRAINT TRIGGER {rule} AFTER INSERT ON org.facilities DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW WHEN (NEW.name = '{site}') EXECUTE FUNCTION platform.{rule}();
            """);
        Answer failed;
        string left;
        try
        {
            failed = await founder.OpenAsync(key, facilityName: site);
            left = await founder.CountAsync();
        }
        finally
        {
            await founder.ExecuteAsync($"DROP FUNCTION platform.{rule}() CASCADE");
        }

        var invalid = await founder.OpenAsync(key, name: " ", facilityName: " ");
        var repeated = await founder.OpenAsync(key, facilityName: site);

        Assert.Equal(HttpStatusCode.InternalServerError, failed.Status);
        Assert.Equal(Nothing, left);
        Assert.Equal(["facilityName", "name"], invalid.Fields.Order());
        Assert.Equal(HttpStatusCode.Created, repeated.Status);
        Assert.Equal(One, await founder.CountAsync());
    }

    [Fact]
    public async Task RequestsAtOnceDoNotPassTheLimitOfAPerson()
    {
        await using var api = OpenHost(Founder.OpenWith("MostOrganizationsPerPerson", 2));
        using var founder = await Founder.RegisterAsync(database, api);

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => founder.OpenAsync(NewKey())));
        await founder.ExecuteAsync(
            "UPDATE identity.onboarding_attempts SET created_at = created_at - interval '31 days' "
            + "WHERE user_id = (SELECT id FROM identity.users WHERE email = $1)", founder.Email);
        var later = await founder.OpenAsync(NewKey());

        Assert.Equal(2, answers.Count(answer => answer.Status == HttpStatusCode.Created));
        Assert.All(answers.Where(answer => answer.Status != HttpStatusCode.Created), answer =>
            Assert.Equal((HttpStatusCode.Conflict, "onboarding.limit_reached"), answer.Refusal));
        Assert.Equal(HttpStatusCode.Created, later.Status);
    }

    [Fact]
    public async Task TheDomainOfAnAddressGivesNoMembershipAndNoHint()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        var domain = $"{organization.Slug}.test";
        await InviteAsync(new OrganizationClient(admin, organization), $"invited@{domain}", organization.FacilityId);
        using var colleague = await Founder.RegisterAsync(database, api, $"colleague@{domain}");
        using var stranger = await Founder.RegisterAsync(database, api);

        var (near, far) = (await colleague.ReadAsync(), await stranger.ReadAsync());
        using var signIn = await colleague.Browser.SignInAsync(organization.Slug, colleague.Email, TestOrganization.Password);

        Assert.All([near, far], state =>
        {
            Assert.Empty(state.GetProperty("invitations").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, state.GetProperty("opened").ValueKind);
        });
        Assert.Equal(HttpStatusCode.Unauthorized, signIn.StatusCode);
        Assert.Equal(Nothing, await colleague.CountAsync());
    }

    [Fact]
    public async Task AnInvitedPersonJoinsInsteadOfOpening()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        var client = new OrganizationClient(admin, organization);
        var email = $"invited@{organization.Slug}.test";
        await InviteAsync(client, email, organization.FacilityId);
        using var stranger = await Founder.RegisterAsync(database, api);
        using var invited = await Founder.RegisterAsync(database, api, email);

        var shown = Assert.Single((await invited.ReadAsync()).GetProperty("invitations").EnumerateArray());
        var address = $"onboarding/invitations/{shown.GetProperty("id").GetGuid()}/accept";
        var foreign = await PostAsync(stranger.Browser, address, new { });
        var accepted = await PostAsync(invited.Browser, address, new { });
        var again = await PostAsync(invited.Browser, address, new { });
        using var signIn = await invited.Browser.SignInAsync(organization.Slug, email, TestOrganization.Password);

        Assert.Equal("Example", shown.GetProperty("organization").GetString());
        Assert.Equal((HttpStatusCode.BadRequest, "invitation.invalid"), foreign.Refusal);
        Assert.Equal((HttpStatusCode.OK, organization.Slug), (
            accepted.Status, accepted.Body.GetProperty("slug").GetString()));
        Assert.Equal((HttpStatusCode.BadRequest, "invitation.invalid"), again.Refusal);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);
        Assert.Equal("Planner", await organization.ExecuteAsync(
            "SELECT string_agg(r.role, ' ') FROM identity.role_assignments r "
            + "JOIN identity.memberships m ON m.id = r.membership_id JOIN identity.users u ON u.id = m.user_id "
            + "WHERE u.email = $1", email));
        Assert.Empty((await invited.ReadAsync()).GetProperty("invitations").EnumerateArray());
    }

    [Fact]
    public async Task ASignedInPersonOpensAnotherOrganization()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var founder = new Founder(database, admin, organization.AdminEmail);

        var opened = await founder.OpenAsync(NewKey());

        Assert.Equal(HttpStatusCode.Created, opened.Status);
        Assert.Equal("2 2 2 2 1", await founder.CountAsync());
    }

    [Fact]
    public async Task TheTimeToOpenAnOrganizationEnds()
    {
        await using var api = OpenHost();
        using var founder = await Founder.RegisterAsync(database, api);

        api.Clock.Advance(TimeSpan.FromMinutes(61));

        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.address_required"), (await founder.OpenAsync(NewKey())).Refusal);
    }

    [Fact]
    public async Task ANewOrganizationSendsFewInvitationsInItsFirstDays()
    {
        await using var api = OpenHost(Founder.OpenWith("MostEarlyMessages", 3));
        var organization = await TestOrganization.CreateAsync(database);
        await MarkAsOpenedAsync(organization, days: 1);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var import = new ImportClient(browser, organization);

        var file = await import.PreviewAsync("People", People(organization, 4));
        var tooMany = await import.ApplyAsync(file);
        var none = await CountInvitationsAsync(organization);
        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(
            index => InviteAsync(client, $"p{index}@{organization.Slug}.test", organization.FacilityId)));
        var sent = answers.First(answer => answer.Status == HttpStatusCode.Created);
        var resent = await client.PostAsync($"invitations/{sent.Id}/resend", new { version = sent.Version });
        await organization.ExecuteAsync(
            "UPDATE identity.onboarding_attempts SET created_at = now() - interval '8 days' WHERE tenant_id = $1",
            organization.Id);
        var later = await InviteAsync(client, $"later@{organization.Slug}.test", organization.FacilityId);

        Assert.Equal((HttpStatusCode.Conflict, "invitation.early_limit"), tooMany.Refusal);
        Assert.Equal(0L, none);
        Assert.Equal(3, answers.Count(answer => answer.Status == HttpStatusCode.Created));
        Assert.All(answers.Where(answer => answer.Status != HttpStatusCode.Created), answer =>
            Assert.Equal((HttpStatusCode.Conflict, "invitation.early_limit"), answer.Refusal));
        Assert.Equal((HttpStatusCode.Conflict, "invitation.early_limit"), resent.Refusal);
        Assert.Equal(HttpStatusCode.Created, later.Status);
    }

    [Fact]
    public async Task ProofsForAJoinLinkCountTooAndThePublicAnswerStaysTheSame()
    {
        await using var api = OpenHost(Founder.OpenWith("MostEarlyMessages", 3));
        var organization = await TestOrganization.CreateAsync(database);
        await MarkAsOpenedAsync(organization, days: 1);
        using var browser = await api.SignInAsync(organization);
        using var guest = api.CreateBrowser();
        var client = new OrganizationClient(browser, organization);
        var code = await CreateLinkAsync(client, organization.FacilityId);

        var open = await client.ReadAsync("join-links/mail-limit");
        var first = await ProveAsync(guest, code, $"p0@{organization.Slug}.test");
        await organization.ExecuteAsync("DELETE FROM identity.join_proofs WHERE tenant_id = $1", organization.Id);

        // One of three messages is used, and its row is gone. Four more requests want the other two.
        var invitations = Enumerable.Range(0, 2).Select(
            index => InviteAsync(client, $"i{index}@{organization.Slug}.test", organization.FacilityId));
        var proofs = Enumerable.Range(1, 2).Select(
            index => ProveAsync(guest, code, $"p{index}@{organization.Slug}.test"));
        var answers = await Task.WhenAll(invitations.Concat(proofs));
        var late = await ProveAsync(guest, code, $"p9@{organization.Slug}.test");
        var refused = await InviteAsync(client, $"i9@{organization.Slug}.test", organization.FacilityId);
        var reached = await client.ReadAsync("join-links/mail-limit");

        Assert.False(open.GetProperty("isReached").GetBoolean());
        Assert.True(reached.GetProperty("isReached").GetBoolean());
        Assert.All([first, .. answers[2..], late], answer => Assert.Equal(
            (HttpStatusCode.NoContent, JsonValueKind.Undefined), (answer.Status, answer.Body.ValueKind)));
        Assert.Equal((HttpStatusCode.Conflict, "invitation.early_limit"), refused.Refusal);
        Assert.Equal(3L, await organization.ExecuteAsync(
            """
            SELECT count(*) FROM platform.outbox WHERE tenant_id = $1
                AND type IN ('invitation.mail_requested', 'join.proof_requested')
            """, organization.Id));
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.join_proofs WHERE tenant_id = $1 AND email LIKE 'p9@%'", organization.Id));
    }

    [Fact]
    public async Task OnASharedBrowserTheSignedInPersonCounts()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var earlier = await Founder.RegisterAsync(database, api);
        var key = earlier.Browser.OnboardingKey;
        using var shared = await api.SignInAsync(organization);
        using var signedIn = new Founder(database, shared, organization.AdminEmail);
        shared.OnboardingKey = key;

        var refused = await signedIn.OpenAsync(NewKey());
        var cleared = shared.OnboardingKey;
        var opened = await signedIn.OpenAsync(NewKey());
        var ended = await earlier.OpenAsync(NewKey());

        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.other_person"), refused.Refusal);
        Assert.True(string.IsNullOrEmpty(cleared));
        Assert.Equal(HttpStatusCode.Created, opened.Status);
        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.address_required"), ended.Refusal);
        Assert.Equal(Nothing, await earlier.CountAsync());
        Assert.Equal("2 2 2 2 1", await signedIn.CountAsync());
    }

    [Fact]
    public async Task ARegistrationEndsTheSessionOfAnotherPersonInTheBrowser()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var shared = await api.SignInAsync(organization);
        var session = shared.SessionKey;
        using var founder = new Founder(database, shared, Address());

        var confirmed = await founder.ConfirmAsync(await founder.CreateCodeAsync());
        var opened = await founder.OpenAsync(NewKey());
        shared.SessionKey = session;
        using var old = await shared.GetAsync($"/api/v1/orgs/{organization.Id}/members");

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Created], [confirmed.Status, opened.Status]);
        Assert.Equal(One, await founder.CountAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnOldKeyOpensNothingAfterSigningInOrOut(bool isSignedOut)
    {
        await using var api = OpenHost();
        using var founder = await Founder.RegisterAsync(database, api);
        var key = founder.Browser.OnboardingKey;
        var opened = await founder.OpenAsync(NewKey());
        using var signIn = await founder.Browser.SignInAsync(
            opened.Body.GetProperty("slug").GetString()!, founder.Email, TestOrganization.Password);
        if (isSignedOut)
        {
            // A second registration session of the person, so that signing out has one to end.
            using var elsewhere = new Founder(database, api.CreateBrowser(), founder.Email);
            await elsewhere.ConfirmAsync(await elsewhere.CreateCodeAsync());
            key = elsewhere.Browser.OnboardingKey;
            await PostAsync(founder.Browser, "auth/sign-out", new { });
        }

        var cleared = founder.Browser.OnboardingKey;
        using var other = new Founder(database, api.CreateBrowser(), founder.Email);
        other.Browser.OnboardingKey = key;
        var refused = await other.OpenAsync(NewKey());

        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);
        Assert.False(string.IsNullOrEmpty(key));
        Assert.True(string.IsNullOrEmpty(cleared));
        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.address_required"), refused.Refusal);
        Assert.Equal(One, await founder.CountAsync());
    }

    [Fact]
    public async Task ClosingTheAccountEndsTheRegistrationInAnotherBrowser()
    {
        await using var api = OpenHost();
        var (organization, founder) = await RegisterMemberAsync(api);
        using var registering = founder;
        using var person = await api.SignInAsync(organization, founder.Email);
        await founder.ConfirmAsync(await founder.CreateCodeAsync(), TestOrganization.Password);

        var closed = await PostAsync(
            person, "profile/close", new Credentials(TestOrganization.Password, null, null));
        var refused = await founder.OpenAsync(NewKey());

        Assert.Equal(HttpStatusCode.NoContent, closed.Status);
        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.address_required"), refused.Refusal);
    }

    [Fact]
    public async Task AnAccountThatIsBeingClosedOpensNoOrganization()
    {
        await using var api = OpenHost();
        var (organization, founder) = await RegisterMemberAsync(api);
        using var registering = founder;
        await founder.ConfirmAsync(await founder.CreateCodeAsync(), TestOrganization.Password);
        await using var held = await HeldOrganization.HoldClosingAccountAsync(database, organization, founder.Email);

        var opening = founder.OpenAsync(NewKey());
        await held.CommitWhenBlockedAsync();

        Assert.Equal((HttpStatusCode.Forbidden, "onboarding.address_required"), (await opening).Refusal);
        Assert.Equal(0L, await founder.ExecuteAsync(
            "SELECT count(*) FROM identity.onboarding_attempts a JOIN identity.users u ON u.id = a.user_id "
            + "WHERE u.email = $1", founder.Email));
    }

    [Fact]
    public async Task APersonEndsTheRegistrationInTheBrowser()
    {
        await using var api = OpenHost();
        using var founder = await Founder.RegisterAsync(database, api);
        var key = founder.Browser.OnboardingKey;

        var ended = await PostAsync(founder.Browser, "onboarding/end", new { });
        var again = await PostAsync(founder.Browser, "onboarding/end", new { });
        var cleared = founder.Browser.OnboardingKey;
        founder.Browser.OnboardingKey = key;

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NoContent], [ended.Status, again.Status]);
        Assert.True(string.IsNullOrEmpty(cleared));
        Assert.Equal(
            (HttpStatusCode.Forbidden, "onboarding.address_required"), (await founder.OpenAsync(NewKey())).Refusal);
    }

    [Fact]
    public async Task AnOrganizationOfTheOperatorHasNoEarlyLimit()
    {
        await using var api = OpenHost(Founder.OpenWith("MostEarlyMessages", 1));
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);

        var applied = await new ImportClient(browser, organization).ImportAsync("People", People(organization, 3));

        Assert.Equal((3, 0, 0), ImportClient.CountsOf(applied));
    }

    [Fact]
    public async Task TheTourFollowsTheRecordsAndCanBeClosedAndOpened()
    {
        await using var api = OpenHost();
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        await organization.ExecuteAsync("UPDATE platform.tenants SET is_tour_open = true WHERE id = $1", organization.Id);
        var member = $"planner@{organization.Slug}.test";

        var before = await client.ReadAsync("settings/setup-tour");
        await organization.AddMemberAsync(member, Role.Planner);
        var after = await client.ReadAsync("settings/setup-tour");
        await client.PostAsync($"locations/{organization.FacilityId}/labels", new { });
        var labeled = await client.ReadAsync("settings/setup-tour");
        var closed = await client.PutAsync("settings/setup-tour", new { isOpen = false });
        var opened = await client.PutAsync("settings/setup-tour", new { isOpen = true });
        using var planner = await api.SignInAsync(organization, member);
        var refused = await new OrganizationClient(planner, organization).GetAsync("settings/setup-tour");

        Assert.Equal((true, "Locations:False People:False Import:False Labels:False"), Describe(before));
        Assert.Equal((true, "Locations:False People:True Import:False Labels:False"), Describe(after));
        Assert.Equal((true, "Locations:False People:True Import:False Labels:True"), Describe(labeled));
        Assert.False(closed.Body.GetProperty("isOpen").GetBoolean());
        Assert.Equal(Describe(labeled), Describe(opened.Body));
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), refused.Refusal);
    }

    [Fact]
    public async Task RegistrationHasTheLimitOfSignIn()
    {
        await using var api = new ApiHost(database, keys, signInsPerMinute: 2) { Settings = Founder.Open };
        using var guest = api.CreateBrowser();
        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            statuses.Add((await PostAsync(guest, "registration/preview", new { code = "A" })).Status);
        }

        Assert.Equal([HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.TooManyRequests], statuses);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static string NewKey() => $"{Guid.NewGuid()}";

    private static string Address() => $"person-{Guid.NewGuid():N}@example.test";

    private static (bool, string) Describe(JsonElement tour) => (
        tour.GetProperty("isOpen").GetBoolean(), string.Join(' ', tour.GetProperty("steps").EnumerateArray().Select(
            step => $"{step.GetProperty("step").GetString()}:{step.GetProperty("isDone").GetBoolean()}")));

    private static string People(TestOrganization organization, int count) =>
        "email,displayName,facilityCode,role\n" + string.Join('\n', Enumerable.Range(0, count)
            .Select(index => $"i{index}@{organization.Slug}.test,,HQ,Planner"));

    /// <summary>A member of an organization who also uses the pages for opening one, in a browser of its own.</summary>
    private async Task<(TestOrganization Organization, Founder Founder)> RegisterMemberAsync(ApiHost api)
    {
        var organization = await TestOrganization.CreateAsync(database);
        var email = $"pat@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Technician);
        return (organization, new Founder(database, api.CreateBrowser(), email));
    }

    private static Task<Answer> PostAsync(BrowserClient browser, string path, object body, string? key = null) =>
        OrganizationClient.AnswerAsync(browser.PostAsync($"/api/v1/{path}", body, key));

    private static Task<Answer> InviteAsync(OrganizationClient client, string email, Guid facilityId) =>
        client.PostAsync("invitations", new { email, grants = new[] { new { role = "Planner", facilityId } } });

    private static Task<Answer> ProveAsync(BrowserClient browser, string code, string email) =>
        PostAsync(browser, "join/account", new { code, email });

    private static async Task<string> CreateLinkAsync(OrganizationClient client, Guid facilityId)
    {
        var created = await client.PostAsync(
            "join-links", new { facilityId, role = "Requester", validDays = 7, maxUses = 10 });
        return created.Body.GetProperty("address").GetString()!.Split("/join#code=")[1];
    }

    private static Task<object?> CountInvitationsAsync(TestOrganization organization) => organization.ExecuteAsync(
        "SELECT count(*) FROM identity.invitations WHERE tenant_id = $1", organization.Id);

    private static Task<object?> MarkAsOpenedAsync(TestOrganization organization, int days) => organization.ExecuteAsync(
        "INSERT INTO identity.onboarding_attempts (id, tenant_id, user_id, key, request_hash, created_at) "
        + "SELECT gen_random_uuid(), $1, user_id, 'key', sha256('key'), now() - make_interval(days => $2) "
        + "FROM identity.memberships WHERE tenant_id = $1", organization.Id, days);

    private ApiHost OpenHost(IReadOnlyDictionary<string, string?>? settings = null) =>
        new(database, keys) { Settings = settings ?? Founder.Open };
}
