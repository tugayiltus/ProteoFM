using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class TeamTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task ALeaderComesFromTheTeamAndLosesTheLeadWhenLeaving()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var first = await client.AddMemberAsync("first", Role.Technician);
        var second = await client.AddMemberAsync("second", Role.Technician);
        var team = await CreateAsync(client, organization.FacilityId, "Electric");

        var filled = await SetMembersAsync(client, team, first);
        var outside = await SetLeaderAsync(client, filled, second);
        var led = await SetLeaderAsync(client, filled, first);
        var extended = await SetMembersAsync(client, led, first, second);
        var left = await SetMembersAsync(client, extended, second);
        var listed = await client.ReadAsync("teams?search=elec&active=true");

        Assert.Equal((HttpStatusCode.Conflict, "team.leader_not_member"), outside.Refusal);
        Assert.Equal(first, led.Body.GetProperty("leaderId").GetGuid());
        Assert.Equal(first, extended.Body.GetProperty("leaderId").GetGuid());
        Assert.Equal(JsonValueKind.Null, left.Body.GetProperty("leaderId").ValueKind);
        var item = Assert.Single(listed.GetProperty("items").EnumerateArray());
        Assert.Equal([second], Members(item));
        Assert.Equal(organization.FacilityId, item.GetProperty("facilityId").GetGuid());
        Assert.Equal(5L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND subject_type = 'team'",
            organization.Id));
    }

    [Fact]
    public async Task TheSearchForAMemberOffersOnlyWhoWorksInTheSite()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var technician = await client.AddMemberAsync("tech", Role.Technician);
        var administrator = await client.MemberAsync(organization.AdminEmail);
        var other = await client.AddFacilityAsync("OTHER");

        var here = await client.ReadAsync($"members?worksIn={organization.FacilityId}&active=true");
        var there = await client.ReadAsync($"members?worksIn={other}&active=true");

        Assert.Equal(
            new[] { administrator, technician }.Order(),
            here.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).Order());
        var only = Assert.Single(there.GetProperty("items").EnumerateArray());
        Assert.Equal(administrator, only.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ALeaderGetsNoAdditionalRight()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var leader = await client.AddMemberAsync("leader", Role.Technician);
        using var leaderBrowser = await api.SignInAsync(organization, $"leader@{organization.Slug}.test");
        var before = await Permissions(leaderBrowser);
        var team = await CreateAsync(client, organization.FacilityId, "Electric");
        var led = await SetLeaderAsync(client, await SetMembersAsync(client, team, leader), leader);

        var own = new OrganizationClient(leaderBrowser, organization);
        Assert.Equal(HttpStatusCode.OK, led.Status);
        Assert.Equal(before, await Permissions(leaderBrowser));
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await own.GetAsync("teams")).Refusal);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"), (await SetMembersAsync(own, led, leader)).Refusal);
    }

    [Fact]
    public async Task AMemberNeedsARoleAtTheFacilityOfTheTeam()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var foreign = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        using var foreignBrowser = await api.SignInAsync(foreign);
        var client = new OrganizationClient(browser, organization);
        var administrator = await client.MemberAsync(organization.AdminEmail);
        var local = await client.AddMemberAsync("local", Role.Technician);
        var stranger = await new OrganizationClient(foreignBrowser, foreign).MemberAsync(foreign.AdminEmail);
        var west = await client.AddFacilityAsync("WEST");
        var team = await CreateAsync(client, west, "West team");

        var elsewhere = await SetMembersAsync(client, team, local);
        var outside = await SetMembersAsync(client, team, stranger);
        var whole = await SetMembersAsync(client, team, administrator);
        await client.PutAsync(
            $"members/{local}/roles", new { version = 1, grants = new[] { new { role = "Technician", facilityId = west } } });
        var moved = await SetMembersAsync(client, whole, administrator, local);

        Assert.Equal(["memberIds"], elsewhere.Fields);
        Assert.Equal(["memberIds"], outside.Fields);
        Assert.Equal(HttpStatusCode.OK, whole.Status);
        Assert.Equal(HttpStatusCode.OK, moved.Status);
    }

    [Fact]
    public async Task ASiteAdministratorWorksInTheOwnSiteAndAPlannerOnlyReads()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        await client.AddMemberAsync("site", Role.FacilityAdmin);
        await client.AddMemberAsync("plan", Role.Planner);
        var west = await client.AddFacilityAsync("WEST");
        var hidden = await CreateAsync(client, west, "West team");
        using var siteBrowser = await api.SignInAsync(organization, $"site@{organization.Slug}.test");
        using var planBrowser = await api.SignInAsync(organization, $"plan@{organization.Slug}.test");
        var site = new OrganizationClient(siteBrowser, organization);
        var planner = new OrganizationClient(planBrowser, organization);

        var own = await CreateAsync(site, organization.FacilityId, "Own team");
        var other = await TryCreateAsync(site, west, "Other");
        var changed = await site.PutAsync($"teams/{hidden.Id}", new { version = 1, name = "Mine" });
        var filtered = await site.ReadAsync($"teams?facilityId={west}");
        var read = await planner.ReadAsync("teams");
        var written = await TryCreateAsync(planner, organization.FacilityId, "Plan");

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), other.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), changed.Refusal);
        Assert.Equal(0, filtered.GetProperty("total").GetInt32());
        Assert.Equal(own.Id, Assert.Single(read.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), written.Refusal);
    }

    [Fact]
    public async Task AnInactiveTeamOrSiteTakesNothingNew()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var first = await client.AddMemberAsync("first", Role.Technician);
        var second = await client.AddMemberAsync("second", Role.Technician);
        var west = await client.AddFacilityAsync("WEST");
        var western = await SwitchAsync(client, await CreateAsync(client, west, "West team"), "deactivate");
        var team = await SetMembersAsync(client, await CreateAsync(client, organization.FacilityId, "Team"), first);
        await client.PostAsync($"locations/{west}/deactivate", new { version = 1 });

        var closed = await SwitchAsync(client, team, "deactivate");
        var added = await SetMembersAsync(client, closed, first, second);
        var led = await SetLeaderAsync(client, closed, first);
        var removed = await SetMembersAsync(client, closed);
        var opened = await SwitchAsync(client, removed, "activate");
        var filled = await SetMembersAsync(client, opened, second);

        Assert.Equal((HttpStatusCode.Conflict, "team.inactive"), added.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "team.inactive"), led.Refusal);
        Assert.Equal(HttpStatusCode.OK, removed.Status);
        Assert.Equal(HttpStatusCode.OK, filled.Status);
        Assert.Equal(["facilityId"], (await TryCreateAsync(client, west, "New")).Fields);
        Assert.Equal(["facilityId"], (await TryCreateAsync(client, Guid.NewGuid(), "New")).Fields);
        Assert.Equal((HttpStatusCode.Conflict, "team.site_inactive"), (await SwitchAsync(client, western, "activate")).Refusal);
    }

    [Fact]
    public async Task ANameIsUniqueInTheSiteAndAStaleChangeIsRefused()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var west = await client.AddFacilityAsync("WEST");
        var team = await CreateAsync(client, organization.FacilityId, "Team");

        var taken = await TryCreateAsync(client, organization.FacilityId, "Team");
        var elsewhere = await TryCreateAsync(client, west, "Team");
        var renamed = await client.PutAsync($"teams/{team.Id}", new { version = team.Version, name = "Night team" });
        var stale = await SetMembersAsync(client, team);
        var empty = await TryCreateAsync(client, west, " ");

        Assert.Equal((HttpStatusCode.Conflict, "team.name_taken"), taken.Refusal);
        Assert.Equal(HttpStatusCode.Created, elsewhere.Status);
        Assert.Equal("Night team", renamed.Body.GetProperty("name").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.Equal(["name"], empty.Fields);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task<string> Permissions(BrowserClient browser) =>
        (await browser.GetJsonAsync("/api/v1/me")).GetProperty("permissions").GetRawText();

    private static IEnumerable<Guid> Members(JsonElement item) =>
        item.GetProperty("members").EnumerateArray().Select(member => member.GetProperty("id").GetGuid());

    private static Task<Answer> TryCreateAsync(OrganizationClient client, Guid facilityId, string name) =>
        client.PostAsync("teams", new { facilityId, name });

    private static async Task<Answer> CreateAsync(OrganizationClient client, Guid facilityId, string name)
    {
        var created = await TryCreateAsync(client, facilityId, name);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created;
    }

    private static Task<Answer> SetMembersAsync(OrganizationClient client, Answer team, params Guid[] memberIds) =>
        client.PutAsync($"teams/{team.Id}/members", new { version = team.Version, memberIds });

    private static Task<Answer> SetLeaderAsync(OrganizationClient client, Answer team, Guid? leaderId) =>
        client.PutAsync($"teams/{team.Id}/leader", new { version = team.Version, leaderId });

    private static Task<Answer> SwitchAsync(OrganizationClient client, Answer team, string action) =>
        client.PostAsync($"teams/{team.Id}/{action}", new { version = team.Version });
}
