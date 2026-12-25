using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class DepartmentTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task ATreeOfDepartmentsHasManagersAndMembers()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var tech = await client.AddMemberAsync("tech", Role.Technician);

        var root = await CreateAsync(client, "OPS");
        var child = await CreateAsync(client, "ELE", root.Id, tech);
        var changed = await client.PutAsync(
            $"departments/{child.Id}/members", new { version = child.Version, memberIds = new[] { tech } });
        var listed = await client.ReadAsync("departments?search=ele&active=true");
        var pages = new List<Guid>();
        foreach (var page in new[] { 1, 2, 3 })
        {
            var read = await client.ReadAsync($"departments?pageSize=1&page={page}");
            Assert.Equal(2, read.GetProperty("total").GetInt32());
            pages.AddRange(read.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
        }

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        var item = Assert.Single(listed.GetProperty("items").EnumerateArray());
        Assert.Equal(root.Id, item.GetProperty("parentId").GetGuid());
        Assert.Equal(["OPS"], item.GetProperty("path").EnumerateArray().Select(name => name.GetString()));
        Assert.Equal(tech, item.GetProperty("manager").GetProperty("id").GetGuid());
        Assert.Equal([tech], Members(item));
        Assert.Equal([root.Id, child.Id], pages);
        Assert.Equal(3L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND subject_type = 'department'",
            organization.Id));
    }

    [Fact]
    public async Task ADepartmentCannotMoveBelowItself()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var root = await CreateAsync(client, "A");
        var middle = await CreateAsync(client, "B", root.Id);
        var leaf = await CreateAsync(client, "C", middle.Id);

        var self = await MoveAsync(client, root, root.Id);
        var below = await MoveAsync(client, root, leaf.Id);

        Assert.Equal((HttpStatusCode.Conflict, "department.cycle"), self.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "department.cycle"), below.Refusal);
    }

    [Fact]
    public async Task TwoParallelMovesCannotBuildACycle()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        for (var round = 0; round < 5; round++)
        {
            var first = await CreateAsync(client, $"X{round}");
            var second = await CreateAsync(client, $"Y{round}");

            var answers = await Task.WhenAll(
                MoveAsync(client, first, second.Id), MoveAsync(client, second, first.Id));

            Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
            Assert.Single(answers, answer => answer.Status == HttpStatusCode.Conflict);
        }
    }

    [Fact]
    public async Task ParentManagerAndMembersMustBeActiveAndOfTheOrganization()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var foreign = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        using var foreignBrowser = await api.SignInAsync(foreign);
        var client = new OrganizationClient(browser, organization);
        var other = new OrganizationClient(foreignBrowser, foreign);
        var stranger = await other.MemberAsync(foreign.AdminEmail);
        var foreignParent = await CreateAsync(other, "F");
        var closed = await client.AddMemberAsync("closed", Role.Planner);
        var department = await CreateAsync(client, "D");
        var inactive = await CreateAsync(client, "I");
        await SwitchAsync(client, inactive, "deactivate");
        await client.PostAsync($"members/{closed}/deactivate", new { version = 1 });

        Assert.Equal(["parentId"], (await TryCreateAsync(client, "N", foreignParent.Id)).Fields);
        Assert.Equal(
            (HttpStatusCode.Conflict, "department.inactive"), (await TryCreateAsync(client, "N", inactive.Id)).Refusal);
        foreach (var person in new[] { stranger, closed, Guid.NewGuid() })
        {
            Assert.Equal(["managerId"], (await TryCreateAsync(client, "N", null, person)).Fields);
            Assert.Equal(["memberIds"], (await client.PutAsync(
                $"departments/{department.Id}/members",
                new { version = department.Version, memberIds = new[] { person } })).Fields);
        }
    }

    [Fact]
    public async Task AMemberWhoLostTheAccessStaysVisibleUntilRemoved()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var leaving = await client.AddMemberAsync("leaving", Role.Planner);
        var staying = await client.AddMemberAsync("staying", Role.Planner);
        var department = await CreateAsync(client, "D", null, leaving);
        var path = $"departments/{department.Id}";
        var filled = await client.PutAsync(
            $"{path}/members", new { version = department.Version, memberIds = new[] { leaving } });
        await client.PostAsync($"members/{leaving}/deactivate", new { version = 1 });

        var extended = await client.PutAsync(
            $"{path}/members", new { version = filled.Version, memberIds = new[] { leaving, staying } });
        var renamed = await client.PutAsync(
            path, new { version = extended.Version, code = "D", name = "New name", managerId = leaving });

        Assert.Equal(HttpStatusCode.OK, extended.Status);
        Assert.Equal(new[] { leaving, staying }.Order(), Members(extended.Body).Order());
        Assert.Equal(HttpStatusCode.OK, renamed.Status);
        Assert.False(renamed.Body.GetProperty("manager").GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task ACodeIsUniqueAndAStaleChangeIsRefused()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var first = await CreateAsync(client, "A");
        var second = await CreateAsync(client, "B");

        var taken = await TryCreateAsync(client, "A");
        var renamed = await client.PutAsync(
            $"departments/{second.Id}", new { version = second.Version, code = "A", name = "B" });
        var changed = await client.PutAsync(
            $"departments/{first.Id}", new { version = first.Version, code = "A", name = "New" });
        var stale = await client.PutAsync(
            $"departments/{first.Id}", new { version = first.Version, code = "A", name = "Old" });
        var empty = await client.PostAsync("departments", new { code = " ", name = "" });

        Assert.Equal((HttpStatusCode.Conflict, "department.code_taken"), taken.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "department.code_taken"), renamed.Refusal);
        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.Equal(["code", "name"], empty.Fields.Order());
    }

    [Fact]
    public async Task DeactivationCoversEverythingBelow()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var person = await client.AddMemberAsync("person", Role.Planner);
        var root = await CreateAsync(client, "A");
        var middle = await CreateAsync(client, "B", root.Id);
        var leaf = await CreateAsync(client, "C", middle.Id);

        var before = await client.ReadAsync("departments?search=A");
        var closed = await SwitchAsync(client, root, "deactivate");
        var inactive = await client.ReadAsync("departments?active=false");
        var early = await client.PostAsync($"departments/{leaf.Id}/activate", new { version = leaf.Version + 1 });
        var filled = await client.PutAsync(
            $"departments/{root.Id}/members", new { version = closed.Version, memberIds = new[] { person } });
        var opened = await SwitchAsync(client, closed, "activate");
        var next = await client.PostAsync($"departments/{middle.Id}/activate", new { version = middle.Version + 1 });

        Assert.Equal(2, before.GetProperty("items")[0].GetProperty("activeBelow").GetInt32());
        Assert.Equal(HttpStatusCode.OK, closed.Status);
        Assert.Equal(3, inactive.GetProperty("total").GetInt32());
        Assert.Equal((HttpStatusCode.Conflict, "department.inactive"), early.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "department.inactive"), filled.Refusal);
        Assert.Equal(HttpStatusCode.OK, opened.Status);
        Assert.Equal(HttpStatusCode.OK, next.Status);
    }

    [Fact]
    public async Task OnlyTheWholeOrganizationChangesDepartmentsAndSeesTheirPeople()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        var client = new OrganizationClient(admin, organization);
        var manager = await client.AddMemberAsync("site", Role.FacilityAdmin);
        await client.AddMemberAsync("tech", Role.Technician);
        await CreateAsync(client, "A", null, manager);
        using var siteBrowser = await api.SignInAsync(organization, $"site@{organization.Slug}.test");
        using var techBrowser = await api.SignInAsync(organization, $"tech@{organization.Slug}.test");
        var site = new OrganizationClient(siteBrowser, organization);

        var read = await site.ReadAsync("departments");
        var written = await TryCreateAsync(site, "B");
        var refused = await new OrganizationClient(techBrowser, organization).GetAsync("departments");

        var item = Assert.Single(read.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("manager").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("members").ValueKind);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), written.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), refused.Refusal);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("deactivate")]
    public async Task ARightThatEndsWhileTheRequestWaitsNoLongerCounts(string action)
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var second = $"second@{organization.Slug}.test";
        await organization.AddMemberAsync(second, Role.OrgAdmin);
        using var browser = await api.SignInAsync(organization, second);
        var client = new OrganizationClient(browser, organization);
        var department = await CreateAsync(client, "A");
        await using var held = await HeldOrganization.HoldAsync(database, organization);

        var request = action switch
        {
            "create" => TryCreateAsync(client, "B"),
            "update" => client.PutAsync(
                $"departments/{department.Id}", new { version = department.Version, code = "A", name = "New" }),
            _ => SwitchAsync(client, department, action),
        };
        await held.EndRolesAsync(second);

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await request).Refusal);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static IEnumerable<Guid> Members(JsonElement item) =>
        item.GetProperty("members").EnumerateArray().Select(member => member.GetProperty("id").GetGuid());

    private static Task<Answer> TryCreateAsync(
        OrganizationClient client, string code, Guid? parentId = null, Guid? managerId = null) =>
        client.PostAsync("departments", new { code, name = code, parentId, managerId });

    private static async Task<Answer> CreateAsync(
        OrganizationClient client, string code, Guid? parentId = null, Guid? managerId = null)
    {
        var created = await TryCreateAsync(client, code, parentId, managerId);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created;
    }

    private static Task<Answer> MoveAsync(OrganizationClient client, Answer department, Guid parentId) =>
        client.PutAsync($"departments/{department.Id}", new
        {
            version = department.Version,
            code = department.Body.GetProperty("code").GetString(),
            name = department.Body.GetProperty("name").GetString(),
            parentId,
        });

    private static Task<Answer> SwitchAsync(OrganizationClient client, Answer department, string action) =>
        client.PostAsync($"departments/{department.Id}/{action}", new { version = department.Version });
}
