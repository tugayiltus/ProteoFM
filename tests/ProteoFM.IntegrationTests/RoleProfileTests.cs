using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The own roles of an organization (ADR-0065). Nobody gives with them what they do not have themselves.</summary>
public sealed class RoleProfileTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private const string Profiles = "role-profiles";
    private static readonly (HttpStatusCode, string) NotHeld = (HttpStatusCode.Forbidden, "role.not_held");
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task AnOwnRoleOpensWhatItNamesAtItsPlaceAndNothingElse()
    {
        var person = await SignInAsync("clerk", Role.Requester);
        var other = await Admin.AddFacilityAsync("OTHER");
        Assert.Equal(Forbidden, (await person.Client.GetAsync("work-orders")).Refusal);
        await CreateWorkAsync();

        var profile = await CreateAsync("Clerk", "ViewWorkOrders", "ManageWorkOrders");
        await GiveAsync(person.Member, (profile, Organization.FacilityId));

        Assert.Single(ItemsOf(await person.Client.ReadAsync("work-orders")));
        Assert.Equal(HttpStatusCode.Created, (await person.Client.PostAsync("work-orders", Work(Organization.FacilityId))).Status);
        Assert.Equal(Forbidden, (await person.Client.PostAsync("work-orders", Work(other))).Refusal);
        Assert.Equal(Forbidden, (await person.Client.GetAsync(Profiles)).Refusal);

        // The own role of a person stays beside it, and the taken one ends at once.
        await GiveAsync(person.Member);
        Assert.Equal(Forbidden, (await person.Client.GetAsync("work-orders")).Refusal);
    }

    /// <summary>The first half of the card: a user cannot give a permission they do not have.</summary>
    [Fact]
    public async Task NobodyGivesAPermissionThatTheyDoNotHave()
    {
        var clerk = await SignInAsync("clerk", Role.Requester);
        var target = await SignInAsync("target", Role.Requester);
        var narrow = await CreateAsync("Personnel", "AssignRoles", "ViewAssets");
        var wide = await CreateAsync("Planning", "ViewAssets", "ManageAssets");
        await GiveAsync(clerk.Member, (narrow, null));

        // Neither with a new role, nor by one that is there, nor with a role of the app.
        Assert.Equal(NotHeld, (await clerk.Client.PostAsync(Profiles, Body("Mine", "ManageAssets"))).Refusal);
        Assert.Equal(NotHeld, (await TryGiveAsync(clerk.Client, target.Member, (wide, null))).Refusal);
        var roles = await clerk.Client.PutAsync($"members/{target.Member}/roles", new
        {
            version = await MemberVersionAsync(target.Member),
            grants = new[] { new { role = "Planner", facilityId = Organization.FacilityId } },
        });
        Assert.Equal(NotHeld, roles.Refusal);

        // What they have they can give.
        var given = await TryGiveAsync(clerk.Client, target.Member, (narrow, Organization.FacilityId));
        Assert.True(given.Status == HttpStatusCode.OK, $"{given.Status} {given.Body}");
        var listed = Assert.Single(ItemsOf(await Admin.ReadAsync("members?search=target")));
        var own = Assert.Single(listed.GetProperty("ownRoles").EnumerateArray());
        Assert.Equal("Personnel", TextOf(own, "name"));
        Assert.Equal(Organization.FacilityId, own.GetProperty("facilityId").GetGuid());
        Assert.Equal(HttpStatusCode.Created, (await clerk.Client.PostAsync(Profiles, Body("Viewer", "ViewAssets"))).Status);
    }

    [Fact]
    public async Task NobodyWidensARoleThatOthersHave()
    {
        var clerk = await SignInAsync("clerk", Role.Requester);
        var holder = await SignInAsync("holder", Role.Requester);
        await GiveAsync(clerk.Member, (await CreateAsync("Personnel", "AssignRoles", "ViewAssets"), null));
        var shared = await CreateAsync("Viewer", "ViewAssets");
        await GiveAsync(holder.Member, (shared, null));

        Assert.Equal(NotHeld, (await clerk.Client.PutAsync($"{Profiles}/{shared}", Change(["ViewAssets", "ViewWorkOrders"]))).Refusal);
        Assert.Equal(Forbidden, (await holder.Client.GetAsync("work-orders")).Refusal);

        // The administrator has it, so the change holds at once for everybody with the role.
        var widened = await Admin.PutAsync($"{Profiles}/{shared}", Change(["ViewAssets", "ViewWorkOrders"]));
        Assert.True(widened.Status == HttpStatusCode.OK, $"{widened.Status} {widened.Body}");
        Assert.Equal(HttpStatusCode.OK, (await holder.Client.GetAsync("work-orders")).Status);

        // Out of use it gives nothing. Whoever lacks a part of it does not touch it.
        Assert.Equal(NotHeld, (await clerk.Client.PutAsync($"{Profiles}/{shared}", Change(["ViewAssets"], 2))).Refusal);
        var stopped = await Admin.PutAsync($"{Profiles}/{shared}", Change(["ViewAssets", "ViewWorkOrders"], 2, isActive: false));
        Assert.Equal(HttpStatusCode.OK, stopped.Status);
        Assert.Equal(Forbidden, (await holder.Client.GetAsync("work-orders")).Refusal);
    }

    /// <summary>An own role never makes an administrator, so it does not count as one when the last is about to go.</summary>
    [Fact]
    public async Task TheLastAdministratorStays()
    {
        var refused = await Admin.PostAsync(Profiles, Body("Boss", "ManageMembers"));
        Assert.Equal(["permissions"], refused.Fields);
        var person = await SignInAsync("clerk", Role.Requester);
        await GiveAsync(person.Member, (await CreateAsync("Personnel", "AssignRoles", "ViewMembers"), null));

        var admin = await Admin.MemberAsync(Organization.AdminEmail);
        var left = await Admin.PutAsync($"members/{admin}/roles", new
        {
            version = await MemberVersionAsync(admin),
            grants = new[] { new { role = "Requester", facilityId = Organization.FacilityId } },
        });
        Assert.Equal((HttpStatusCode.Conflict, "member.last_admin"), left.Refusal);
    }

    [Fact]
    public async Task TheRolesOfTheAppStayAsTheyWere()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        await GiveAsync(planner.Member, (await CreateAsync("Viewer", "ViewAssets"), null));

        Assert.Equal(HttpStatusCode.Created, (await planner.Client.PostAsync("work-orders", Work(Organization.FacilityId))).Status);
        Assert.Equal(Forbidden, (await planner.Client.GetAsync("automation-rules")).Refusal);
    }

    [Fact]
    public async Task ANameStandsOnceAndTheVersionCounts()
    {
        var profile = await CreateAsync("Viewer", "ViewAssets");
        Assert.Equal(
            (HttpStatusCode.Conflict, "role_profile.name_taken"),
            (await Admin.PostAsync(Profiles, Body("Viewer", "ViewAssets"))).Refusal);
        Assert.Equal(["name", "permissions"], (await Admin.PostAsync(Profiles, Body(" "))).Fields.Order());
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync($"{Profiles}/{profile}", Change(["ViewAssets"]))).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await Admin.PutAsync($"{Profiles}/{profile}", Change(["ViewAssets"]))).Refusal);
        Assert.Equal(NotFound, (await Admin.PutAsync($"{Profiles}/{Guid.NewGuid()}", Change(["ViewAssets"]))).Refusal);
    }

    /// <summary>Every permission of the app stands in an own role, but for those that decide who can do what.</summary>
    [Fact]
    public async Task OnlyMembersAndSettingsStayWithTheAdministrators()
    {
        Permission[] kept = [Permission.ManageMembers, Permission.ManageOrgSettings, Permission.ManageIntegrations];
        string[] offered = [.. Enum.GetValues<Permission>().Except(kept).Select(permission => permission.ToString()).Order()];

        var list = await Admin.ReadAsync(Profiles);

        Assert.Equal(offered, list.GetProperty("offered").EnumerateArray().Select(row => row.GetString()!).Order());
        await CreateAsync("Everything", offered);
        foreach (var permission in kept)
        {
            Assert.Equal(["permissions"], (await Admin.PostAsync(Profiles, Body("Kept", permission.ToString()))).Fields);
        }
    }

    /// <summary>Money needs its own permission, also in the answer to a change.</summary>
    [Fact]
    public async Task ARoleForPartsShowsNoPriceAndARoleForOneSiteChangesNoPart()
    {
        var keeper = await SignInAsync("keeper", Role.Requester);
        var other = await SignInAsync("other", Role.Requester);
        var profile = await CreateAsync("Parts", "ManageParts");
        await GiveAsync(keeper.Member, (profile, null));
        await GiveAsync(other.Member, (profile, Organization.FacilityId));
        var part = new { sku = "OWN-1", name = "Filter", unit = "Piece", unitCost = 12.5, currency = "EUR" };

        var made = await keeper.Client.PostAsync("parts", part);

        Assert.True(made.Status == HttpStatusCode.Created, $"{made.Status} {made.Body}");
        var item = made.Body.GetProperty("part");
        var id = item.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, item.GetProperty("unitCost").ValueKind);
        Assert.Equal(Forbidden, (await keeper.Client.GetAsync($"parts/{id}")).Refusal);
        Assert.Equal(Forbidden, (await other.Client.PostAsync("parts", part)).Refusal);
        Assert.Equal(12.5m, (await Admin.ReadAsync($"parts/{id}")).GetProperty("part").GetProperty("unitCost").GetDecimal());
    }

    private static object Body(string name, params string[] permissions) => new { name, permissions };

    private static object Change(string[] permissions, int version = 1, bool isActive = true) =>
        new { name = "Viewer", permissions, isActive, version };

    private object Work(Guid facilityId) => new
    {
        facilityId,
        workTypeId = WorkType,
        priority = "Medium",
        title = "Door",
        description = "It does not close.",
    };

    private async Task<Guid> CreateAsync(string name, params string[] permissions)
    {
        var created = await Admin.PostAsync(Profiles, Body(name, permissions));
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Id;
    }

    private async Task GiveAsync(Guid member, params (Guid Profile, Guid? Facility)[] grants)
    {
        var given = await TryGiveAsync(Admin, member, grants);
        Assert.True(given.Status == HttpStatusCode.OK, $"{given.Status} {given.Body}");
    }

    private async Task<Answer> TryGiveAsync(
        OrganizationClient person, Guid member, params (Guid Profile, Guid? Facility)[] grants) =>
        await person.PutAsync($"members/{member}/role-profiles", new
        {
            version = await MemberVersionAsync(member),
            grants = grants.Select(grant => new { profileId = grant.Profile, facilityId = grant.Facility }),
        });
}
