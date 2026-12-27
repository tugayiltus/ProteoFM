using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class MemberTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task SearchAndPagesReachTheLastMember()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var foreign = await TestOrganization.CreateAsync(database);
        await foreign.AddMemberAsync($"stranger@{foreign.Slug}.test", Role.Planner);
        await organization.AddMemberAsync($"tech@{organization.Slug}.test", Role.Technician);
        await organization.AddMemberAsync($"plan@{organization.Slug}.test", Role.Planner);
        using var browser = await api.SignInAsync(organization);

        var pages = new List<Guid>();
        foreach (var page in new[] { 1, 2, 3, 4 })
        {
            var read = await browser.GetJsonAsync($"{Path(organization)}?pageSize=1&page={page}");
            Assert.Equal(3, read.GetProperty("total").GetInt32());
            pages.AddRange(read.GetProperty("items").EnumerateArray().Select(Id));
        }

        var found = await browser.GetJsonAsync($"{Path(organization)}?search=TECH@&role=Technician&active=true");
        var member = Assert.Single(found.GetProperty("items").EnumerateArray());

        Assert.Equal(3, pages.Distinct().Count());
        Assert.Equal($"tech@{organization.Slug}.test", member.GetProperty("email").GetString());
        Assert.Equal([$"Technician {organization.FacilityId}"], Grants(member));
    }

    [Fact]
    public async Task ChangedRolesHoldInAnOpenSession()
    {
        await using var api = new ApiHost(database, keys);
        var (organization, email) = await WithMemberAsync(Role.Requester);
        using var admin = await api.SignInAsync(organization);
        using var person = await api.SignInAsync(organization, email);
        var member = await FindAsync(admin, organization, email);
        using var before = await person.GetAsync($"/api/v1/orgs/{organization.Id}/locations");

        using var changed = await SetRolesAsync(
            admin, organization, member, [("Planner", organization.FacilityId), ("Technician", organization.FacilityId)]);
        using var after = await person.GetAsync($"/api/v1/orgs/{organization.Id}/locations");
        using var stale = await SetRolesAsync(admin, organization, member, [("Planner", organization.FacilityId)]);

        Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), await ReadAsync(stale));
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND subject_id = $2 "
            + "AND action = 'member.roles_changed'", organization.Id, Id(member)));
    }

    [Fact]
    public async Task ARoleNeedsTheScopeThatFitsIt()
    {
        await using var api = new ApiHost(database, keys);
        var (organization, email) = await WithMemberAsync(Role.Requester);
        var foreign = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        var member = await FindAsync(admin, organization, email);

        using var site = await SetRolesAsync(admin, organization, member, [("OrgAdmin", organization.FacilityId)]);
        using var whole = await SetRolesAsync(admin, organization, member, [("Planner", null)]);
        using var other = await SetRolesAsync(admin, organization, member, [("Planner", foreign.FacilityId)]);

        Assert.Equal((HttpStatusCode.BadRequest, "member.grant_scope"), await ReadAsync(site));
        Assert.Equal((HttpStatusCode.BadRequest, "member.grant_scope"), await ReadAsync(whole));
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), await ReadAsync(other));
    }

    [Fact]
    public async Task TheLastAdministratorStays()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        var self = await FindAsync(admin, organization, organization.AdminEmail);

        using var demoted = await SetRolesAsync(admin, organization, self, [("Planner", organization.FacilityId)]);
        using var deactivated = await SwitchAsync(admin, organization, self, "deactivate");

        Assert.Equal((HttpStatusCode.Conflict, "member.last_admin"), await ReadAsync(demoted));
        Assert.Equal((HttpStatusCode.Conflict, "member.last_admin"), await ReadAsync(deactivated));
    }

    [Fact]
    public async Task TheLastEmergencyAdministratorStays()
    {
        await using var api = new ApiHost(database, keys);
        var (organization, email) = await WithMemberAsync(Role.OrgAdmin);
        using var admin = await api.SignInAsync(organization, email);
        var emergency = await FindAsync(admin, organization, organization.AdminEmail);

        using var demoted = await SetRolesAsync(admin, organization, emergency, []);
        using var deactivated = await SwitchAsync(admin, organization, emergency, "deactivate");

        Assert.True(emergency.GetProperty("isEmergencyAdmin").GetBoolean());
        Assert.Equal((HttpStatusCode.Conflict, "member.last_emergency_admin"), await ReadAsync(demoted));
        Assert.Equal((HttpStatusCode.Conflict, "member.last_emergency_admin"), await ReadAsync(deactivated));
    }

    [Fact]
    public async Task TwoAdministratorsCannotRemoveEachOther()
    {
        await using var api = new ApiHost(database, keys);
        for (var round = 0; round < 5; round++)
        {
            var (organization, email) = await WithMemberAsync(Role.OrgAdmin);
            // Another person keeps the emergency flag, so only the rule about the last administrator can stop them.
            var keeper = $"keeper@{organization.Slug}.test";
            await organization.AddMemberAsync(keeper, Role.Planner);
            await organization.ExecuteAsync(
                "UPDATE identity.memberships SET is_emergency_admin = true WHERE tenant_id = $1", organization.Id);
            await organization.ExecuteAsync(
                "UPDATE identity.memberships m SET is_emergency_admin = false FROM identity.users u "
                + "WHERE m.tenant_id = $1 AND u.id = m.user_id AND u.email <> $2", organization.Id, keeper);
            using var first = await api.SignInAsync(organization);
            using var second = await api.SignInAsync(organization, email);
            var left = await FindAsync(first, organization, organization.AdminEmail);
            var right = await FindAsync(first, organization, email);

            var responses = await Task.WhenAll(
                SwitchAsync(first, organization, right, "deactivate"),
                SwitchAsync(second, organization, left, "deactivate"));

            Assert.Single(responses, item => item.StatusCode == HttpStatusCode.OK);
            Assert.Equal(2L, await organization.ExecuteAsync(
                "SELECT count(*) FROM identity.memberships WHERE tenant_id = $1 AND is_active", organization.Id));
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task AFacilityAdministratorManagesTheOwnFacilityOnly()
    {
        await using var api = new ApiHost(database, keys);
        var (organization, email) = await WithMemberAsync(Role.FacilityAdmin);
        var worker = $"worker@{organization.Slug}.test";
        await organization.AddMemberAsync(worker, Role.Technician);
        using var admin = await api.SignInAsync(organization);
        using var created = await admin.PostAsync(
            $"/api/v1/orgs/{organization.Id}/locations",
            new { kind = "Facility", code = "S2", name = "Second", timeZone = "Europe/Berlin" });
        var second = Id(await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken));
        using var both = await SetRolesAsync(
            admin, organization, await FindAsync(admin, organization, worker),
            [("Technician", organization.FacilityId), ("Planner", second)]);
        using var manager = await api.SignInAsync(organization, email);
        var seen = await manager.GetJsonAsync(Path(organization));
        var member = await FindAsync(manager, organization, worker);

        using var other = await SetRolesAsync(manager, organization, member, [("Technician", second)]);
        using var whole = await SetRolesAsync(manager, organization, member, [("OrgAdmin", null)]);
        using var close = await SwitchAsync(manager, organization, member, "deactivate");
        using var hidden = await SetRolesAsync(
            manager, organization, await FindAsync(admin, organization, organization.AdminEmail), []);
        using var own = await SetRolesAsync(manager, organization, member, [("Requester", organization.FacilityId)]);

        Assert.Equal(HttpStatusCode.OK, both.StatusCode);
        Assert.Equal(2, seen.GetProperty("total").GetInt32());
        Assert.Equal([$"Technician {organization.FacilityId}"], Grants(member));
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, whole.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, close.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(
            new[] { $"Planner {second}", $"Requester {organization.FacilityId}" },
            Grants(await FindAsync(admin, organization, worker)));
    }

    /// <summary>
    /// The role of a guard opens the incidents. An administrator of a facility, who does not see them, cannot give it to
    /// anybody, and can still change the other roles of a guard.
    /// </summary>
    [Fact]
    public async Task OnlySomebodyWhoSeesIncidentsMakesAGuard()
    {
        await using var api = new ApiHost(database, keys);
        var (organization, email) = await WithMemberAsync(Role.FacilityAdmin);
        var worker = $"worker@{organization.Slug}.test";
        await organization.AddMemberAsync(worker, Role.Technician);
        using var admin = await api.SignInAsync(organization);
        using var manager = await api.SignInAsync(organization, email);
        var site = organization.FacilityId;

        using var refused = await SetRolesAsync(
            manager, organization, await FindAsync(manager, organization, worker), [("SecurityGuard", site)]);
        using var self = await SetRolesAsync(
            manager, organization, await FindAsync(manager, organization, email),
            [("FacilityAdmin", site), ("SecurityGuard", site)]);
        var client = new OrganizationClient(manager, organization);
        var invited = await client.PostAsync("invitations", new
        {
            email = $"new@{organization.Slug}.test",
            grants = new[] { new { role = "SecurityGuard", facilityId = site } },
        });
        using var given = await SetRolesAsync(
            admin, organization, await FindAsync(admin, organization, worker), [("SecurityGuard", site)]);
        using var kept = await SetRolesAsync(
            manager, organization, await FindAsync(manager, organization, worker),
            [("SecurityGuard", site), ("Technician", site)]);

        Assert.Equal((HttpStatusCode.Forbidden, "role.not_held"), await ReadAsync(refused));
        Assert.Equal((HttpStatusCode.Forbidden, "role.not_held"), await ReadAsync(self));
        Assert.Equal((HttpStatusCode.Forbidden, "role.not_held"), invited.Refusal);
        Assert.Equal(HttpStatusCode.OK, given.StatusCode);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
    }

    [Fact]
    public async Task DeactivationEndsTheSessionsOfThisOrganizationOnly()
    {
        await using var api = new ApiHost(database, keys);
        var (organization, email) = await WithMemberAsync(Role.Planner);
        var other = await TestOrganization.CreateAsync(database);
        await other.AddMemberAsync(email, Role.Planner);
        using var admin = await api.SignInAsync(organization);
        using var here = await api.SignInAsync(organization, email);
        using var there = await api.SignInAsync(other, email);
        var member = await FindAsync(admin, organization, email);

        using var closed = await SwitchAsync(admin, organization, member, "deactivate");
        using var ended = await here.GetAsync("/api/v1/me");
        using var open = await there.GetAsync("/api/v1/me");
        var inactive = await FindAsync(admin, organization, email);
        using var opened = await SwitchAsync(admin, organization, inactive, "activate");
        using var still = await here.GetAsync("/api/v1/me");
        using var again = await api.SignInAsync(organization, email);

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.False(inactive.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, still.StatusCode);
        Assert.Equal([$"Planner {organization.FacilityId}"], Grants(await FindAsync(admin, organization, email)));
    }

    [Theory]
    [InlineData("roles")]
    [InlineData("deactivate")]
    public async Task ARightThatEndsWhileTheRequestWaitsNoLongerCounts(string action)
    {
        await using var api = new ApiHost(database, keys);
        var (organization, email) = await WithMemberAsync(Role.Requester);
        var second = $"second@{organization.Slug}.test";
        await organization.AddMemberAsync(second, Role.OrgAdmin);
        using var admin = await api.SignInAsync(organization, second);
        var member = await FindAsync(admin, organization, email);
        await using var held = await HeldOrganization.HoldAsync(database, organization);

        var request = action == "roles"
            ? SetRolesAsync(admin, organization, member, [("Planner", organization.FacilityId)])
            : SwitchAsync(admin, organization, member, action);
        await held.EndRolesAsync(second);
        using var refused = await request;

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), await ReadAsync(refused));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Path(TestOrganization organization) => $"/api/v1/orgs/{organization.Id}/members";

    private static Guid Id(JsonElement item) => item.GetProperty("id").GetGuid();

    private static IEnumerable<string> Grants(JsonElement member) => member.GetProperty("grants").EnumerateArray()
        .Select(grant => $"{grant.GetProperty("role").GetString()} {grant.GetProperty("facilityId")}").Order();

    private static async Task<JsonElement> FindAsync(BrowserClient browser, TestOrganization organization, string email)
    {
        var found = await browser.GetJsonAsync($"{Path(organization)}?search={Uri.EscapeDataString(email)}");
        return Assert.Single(found.GetProperty("items").EnumerateArray());
    }

    private static Task<HttpResponseMessage> SetRolesAsync(
        BrowserClient browser, TestOrganization organization, JsonElement member, (string Role, Guid? FacilityId)[] grants) =>
        browser.PutAsync($"{Path(organization)}/{Id(member)}/roles", new
        {
            version = member.GetProperty("version").GetInt32(),
            grants = grants.Select(grant => new { role = grant.Role, facilityId = grant.FacilityId }),
        });

    private static Task<HttpResponseMessage> SwitchAsync(
        BrowserClient browser, TestOrganization organization, JsonElement member, string action) =>
        browser.PostAsync(
            $"{Path(organization)}/{Id(member)}/{action}", new { version = member.GetProperty("version").GetInt32() });

    private static async Task<(HttpStatusCode Status, string? Code)> ReadAsync(HttpResponseMessage response) =>
        (response.StatusCode, await BrowserClient.ReadCodeAsync(response));

    private async Task<(TestOrganization Organization, string Email)> WithMemberAsync(Role role)
    {
        var organization = await TestOrganization.CreateAsync(database);
        var email = $"person@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return (organization, email);
    }
}
