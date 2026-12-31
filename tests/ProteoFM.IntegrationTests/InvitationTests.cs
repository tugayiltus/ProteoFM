using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(SendsMail))]
public sealed class InvitationTests(DatabaseFixture database, MailFixture mail) : IDisposable
{
    private const string Invitations = "identity.invitations";
    private const string Accept = "/api/v1/invitations/accept";
    private const string Password = "another-long-pass-phrase";
    private static readonly (HttpStatusCode, string?) Invalid = (HttpStatusCode.BadRequest, "invitation.invalid");
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ANewPersonSetsAPasswordAndIsSignedIn()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var worker = await StartWorkerAsync();
        using var logs = new LogRecorder();
        logs.Listen(api.Services);
        logs.Listen(worker.Services);
        var client = new OrganizationClient(admin, organization);
        var email = $"new@{organization.Slug}.test";

        var invited = await InviteAsync(client, email, Role.Planner, organization.FacilityId);
        var code = await ReadCodeAsync(email);
        using var guest = api.CreateBrowser();
        var weak = await AcceptAsync(guest, code, "short");
        var accepted = await AcceptAsync(guest, code);
        var again = await AcceptAsync(guest, code);
        using var stranger = api.CreateBrowser();
        var used = await AcceptAsync(stranger, code);
        var me = await guest.GetJsonAsync("/api/v1/me");
        using var later = api.CreateBrowser();
        using var signIn = await later.SignInAsync(organization.Slug, email, Password);

        Assert.Equal(HttpStatusCode.Created, invited.Status);
        Assert.Equal("Pending", invited.Body.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, weak.Status);
        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.Equal(organization.Id, accepted.Body.GetProperty("organizationId").GetGuid());
        Assert.Equal([Invalid, Invalid], [again.Refusal, used.Refusal]);
        Assert.Equal("New Person", me.GetProperty("user").GetProperty("displayName").GetString());
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);
        var member = Assert.Single((await client.ReadAsync("members?search=new@")).GetProperty("items").EnumerateArray());
        var grant = Assert.Single(member.GetProperty("grants").EnumerateArray());
        Assert.Equal("Planner", grant.GetProperty("role").GetString());
        Assert.Equal(organization.FacilityId, grant.GetProperty("facilityId").GetGuid());
        Assert.Equal("Accepted", Assert.Single(await ListAsync(client)).GetProperty("status").GetString());
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND position($2 in payload::text) > 0) "
            + "+ (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND position($2 in details::text) > 0)",
            organization.Id, code));
        Assert.NotEmpty(logs.Lines);
        Assert.DoesNotContain(logs.Lines, line => line.Contains(code, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RevokedExpiredReplacedAndUnknownCodesLookTheSame()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var worker = await StartWorkerAsync();
        var client = new OrganizationClient(admin, organization);
        var revokedEmail = $"revoked@{organization.Slug}.test";
        var resentEmail = $"resent@{organization.Slug}.test";
        var revoked = await InviteAsync(client, revokedEmail, Role.Requester, organization.FacilityId);
        var resent = await InviteAsync(client, resentEmail, Role.Requester, organization.FacilityId);
        var revokedCode = await ReadCodeAsync(revokedEmail);
        var oldCode = await ReadCodeAsync(resentEmail);

        var closed = await client.PostAsync($"invitations/{revoked.Id}/revoke", new { version = revoked.Version });
        var renewed = await client.PostAsync($"invitations/{resent.Id}/resend", new { version = resent.Version });
        var stale = await client.PostAsync($"invitations/{resent.Id}/resend", new { version = resent.Version });
        var closedAgain = await client.PostAsync($"invitations/{revoked.Id}/resend", new { version = closed.Version });
        var newCode = await ReadCodeAsync(resentEmail, 2);
        using var guest = api.CreateBrowser();
        var answers = new List<(HttpStatusCode, string?)>();
        foreach (var code in new[] { revokedCode, oldCode, new string('0', 64), "nonsense", string.Empty })
        {
            answers.Add((await AcceptAsync(guest, code)).Refusal);
        }

        api.Clock.Advance(Lifetime);
        answers.Add((await AcceptAsync(guest, newCode)).Refusal);

        Assert.Equal("Revoked", closed.Body.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, renewed.Status);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "invitation.closed"), closedAgain.Refusal);
        Assert.NotEqual(oldCode, newCode);
        Assert.All(answers, answer => Assert.Equal(Invalid, answer));
    }

    [Fact]
    public async Task AnExistingAccountSignsInAndKeepsItsPassword()
    {
        await using var api = new ApiHost(database, keys);
        var home = await TestOrganization.CreateAsync(database);
        var organization = await TestOrganization.CreateAsync(database);
        await home.AddMemberAsync($"other@{home.Slug}.test", Role.Requester);
        using var admin = await api.SignInAsync(organization);
        using var worker = await StartWorkerAsync();
        var client = new OrganizationClient(admin, organization);
        await InviteAsync(client, home.AdminEmail.ToUpperInvariant(), Role.Technician, organization.FacilityId);
        var code = await ReadCodeAsync(home.AdminEmail);

        using var guest = api.CreateBrowser();
        var unknown = await AcceptAsync(guest, code);
        using var other = await api.SignInAsync(home, $"other@{home.Slug}.test");
        var wrong = await AcceptAsync(other, code);
        using var person = await api.SignInAsync(home);
        var accepted = await AcceptAsync(person, code, password: null);
        using var moved = await person.PostAsync("/api/v1/auth/organization", new { organizationId = organization.Id });
        using var changed = await guest.SignInAsync(organization.Slug, home.AdminEmail, Password);
        using var kept = await guest.SignInAsync(organization.Slug, home.AdminEmail, TestOrganization.Password);

        Assert.Equal((HttpStatusCode.Conflict, "invitation.sign_in_required"), unknown.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "invitation.other_account"), wrong.Refusal);
        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.Equal(HttpStatusCode.NoContent, moved.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, changed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, kept.StatusCode);
    }

    [Fact]
    public async Task AcceptingTwiceAtTheSameTimeCreatesOneMember()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var worker = await StartWorkerAsync();
        var client = new OrganizationClient(admin, organization);
        var email = $"twice@{organization.Slug}.test";
        await InviteAsync(client, email, Role.Requester, organization.FacilityId);
        var code = await ReadCodeAsync(email);
        using var first = api.CreateBrowser();
        using var second = api.CreateBrowser();

        var answers = await Task.WhenAll(AcceptAsync(first, code), AcceptAsync(second, code));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.BadRequest], answers.Select(answer => answer.Status).Order());
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id WHERE u.email = $1",
            email));
    }

    [Fact]
    public async Task TwoOrganizationsInviteTheSameNewPersonAtTheSameTime()
    {
        await using var api = new ApiHost(database, keys);
        var one = await TestOrganization.CreateAsync(database);
        var two = await TestOrganization.CreateAsync(database);
        using var worker = await StartWorkerAsync();
        var email = $"both@{one.Slug}.test";
        foreach (var organization in new[] { one, two })
        {
            using var admin = await api.SignInAsync(organization);
            await InviteAsync(
                new OrganizationClient(admin, organization), email, Role.Requester, organization.FacilityId);
        }

        var codes = (await mail.WaitAsync(email, 2)).Select(ReadCode).ToArray();
        foreach (var code in codes)
        {
            await database.WaitForCodeAsync(Invitations, code);
        }

        using var first = api.CreateBrowser();
        using var second = api.CreateBrowser();

        var answers = await Task.WhenAll(AcceptAsync(first, codes[0]), AcceptAsync(second, codes[1]));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        var refused = Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK);
        Assert.Equal((HttpStatusCode.Conflict, "invitation.sign_in_required"), refused.Refusal);
    }

    [Fact]
    public async Task AnInviterWhoLostTheRightGivesNoAccess()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var manager = $"manager@{organization.Slug}.test";
        await organization.AddMemberAsync(manager, Role.FacilityAdmin);
        using var browser = await api.SignInAsync(organization, manager);
        using var worker = await StartWorkerAsync();
        var client = new OrganizationClient(browser, organization);
        var email = $"late@{organization.Slug}.test";
        await InviteAsync(client, email, Role.Technician, organization.FacilityId);
        var code = await ReadCodeAsync(email);
        await organization.DeactivateMemberAsync(manager);
        using var guest = api.CreateBrowser();

        var refused = await AcceptAsync(guest, code);

        Assert.Equal(Invalid, refused.Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync("SELECT count(*) FROM identity.users WHERE email = $1", email));
    }

    [Fact]
    public async Task AFacilityAdministratorInvitesOnlyToTheOwnSites()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var manager = $"manager@{organization.Slug}.test";
        await organization.AddMemberAsync(manager, Role.FacilityAdmin);
        using var admin = await api.SignInAsync(organization);
        var whole = new OrganizationClient(admin, organization);
        var elsewhere = await whole.AddFacilityAsync("WEST");
        var hidden = await InviteAsync(whole, $"west@{organization.Slug}.test", Role.Planner, elsewhere);
        var high = await InviteAsync(whole, $"high@{organization.Slug}.test", Role.OrgAdmin, null);
        using var browser = await api.SignInAsync(organization, manager);
        var client = new OrganizationClient(browser, organization);

        var administrator = await InviteAsync(client, $"a@{organization.Slug}.test", Role.OrgAdmin, null);
        var foreign = await InviteAsync(client, $"b@{organization.Slug}.test", Role.Planner, elsewhere);
        var own = await InviteAsync(client, $"c@{organization.Slug}.test", Role.Planner, organization.FacilityId);
        var revoke = await client.PostAsync($"invitations/{hidden.Id}/revoke", new { version = hidden.Version });
        var resend = await client.PostAsync($"invitations/{high.Id}/resend", new { version = high.Version });

        (HttpStatusCode, string?) forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
        (HttpStatusCode, string?) missing = (HttpStatusCode.NotFound, "invitation.not_found");
        Assert.Equal([forbidden, forbidden], [administrator.Refusal, foreign.Refusal]);
        Assert.Equal([missing, missing], [revoke.Refusal, resend.Refusal]);
        Assert.Equal([own.Id], (await ListAsync(client)).Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal(3, (await ListAsync(whole)).Count);
    }

    [Fact]
    public async Task AnInvitationNeedsAFreshAddressAndARole()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        var client = new OrganizationClient(admin, organization);
        var closed = await client.AddFacilityAsync("CLOSED");
        await client.PostAsync($"locations/{closed}/deactivate", new { version = 1 });
        await InviteAsync(client, $"open@{organization.Slug}.test", Role.Planner, organization.FacilityId);

        var pending = await InviteAsync(
            client, $" OPEN@{organization.Slug}.test ", Role.Planner, organization.FacilityId);
        var member = await InviteAsync(client, organization.AdminEmail, Role.Planner, organization.FacilityId);
        var address = await InviteAsync(client, "not an address", Role.Planner, organization.FacilityId);
        var inactive = await InviteAsync(client, $"x@{organization.Slug}.test", Role.Planner, closed);
        var foreign = await InviteAsync(client, $"x@{organization.Slug}.test", Role.Planner, other.FacilityId);
        var none = await client.PostAsync(
            "invitations", new { email = $"x@{organization.Slug}.test", grants = Array.Empty<object>() });

        Assert.Equal((HttpStatusCode.Conflict, "invitation.pending"), pending.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "invitation.already_member"), member.Refusal);
        Assert.Equal(["email"], address.Fields);
        Assert.Equal(["grants"], none.Fields);
        Assert.All([inactive, foreign], answer => Assert.True((int)answer.Status is >= 400 and < 500));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static Task<Answer> InviteAsync(OrganizationClient client, string email, Role role, Guid? facilityId) =>
        client.PostAsync("invitations", new { email, grants = new[] { new { role = role.ToString(), facilityId } } });

    private static async Task<List<JsonElement>> ListAsync(OrganizationClient client) =>
        [.. (await client.ReadAsync("invitations")).GetProperty("items").EnumerateArray()];

    private static async Task<Answer> AcceptAsync(BrowserClient browser, string code, string? password = Password)
    {
        using var response = await browser.PostAsync(Accept, new { code, displayName = "New Person", password });
        return new Answer(
            response.StatusCode,
            JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Token)));
    }

    private static string ReadCode(Mail message) => message.ReadLink("/invitations/accept")["code"];

    private async Task<string> ReadCodeAsync(string email, int count = 1)
    {
        var code = ReadCode((await mail.WaitAsync(email, count))[0]);
        await database.WaitForCodeAsync(Invitations, code);
        return code;
    }

    private async Task<IHost> StartWorkerAsync()
    {
        var settings = database.WorkerSettings.Concat(mail.Settings).Append(new("DataProtection:KeysPath", keys));
        var worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        return worker;
    }
}
