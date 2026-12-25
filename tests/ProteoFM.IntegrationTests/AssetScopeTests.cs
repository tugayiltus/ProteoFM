using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class AssetScopeTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task ASiteRoleSeesAndChangesOnlyItsFacility()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await client.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var west = await client.AddFacilityAsync("WEST");
        var own = await CreateAsync(client, category.Id, organization.FacilityId, "P-1");
        var hidden = await CreateAsync(client, category.Id, west, "P-2");
        await client.AddMemberAsync("site", Role.FacilityAdmin);
        await client.AddMemberAsync("tech", Role.Technician);
        using var siteBrowser = await api.SignInAsync(organization, $"site@{organization.Slug}.test");
        using var techBrowser = await api.SignInAsync(organization, $"tech@{organization.Slug}.test");
        var site = new OrganizationClient(siteBrowser, organization);
        var technician = new OrganizationClient(techBrowser, organization);

        var listed = await site.ReadAsync("assets");
        var read = await site.GetAsync($"assets/{hidden.Id}");
        var history = await site.GetAsync($"assets/{hidden.Id}/history");
        var status = await site.PostAsync($"assets/{hidden.Id}/operating-status", new { version = 1, status = "Down" });
        var elsewhere = await CreateAsync(site, category.Id, west, "P-3");
        var written = await technician.PostAsync($"assets/{own.Id}/operating-status", new { version = 1, status = "Down" });
        var allowed = await technician.GetAsync($"assets/{own.Id}");

        Assert.Equal(own.Id, Assert.Single(Items(listed)).GetProperty("id").GetGuid());
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), read.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), history.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), status.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), elsewhere.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), written.Refusal);
        Assert.Equal(HttpStatusCode.OK, allowed.Status);
    }

    [Fact]
    public async Task ARequesterGetsTheNameTheCodeAndThePathOnly()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await client.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var west = await client.AddFacilityAsync("WEST");
        var own = await CreateAsync(client, category.Id, organization.FacilityId, "P-1");
        await CreateAsync(client, category.Id, west, "P-2");
        await client.AddMemberAsync("asks", Role.Requester);
        using var asksBrowser = await api.SignInAsync(organization, $"asks@{organization.Slug}.test");
        var requester = new OrganizationClient(asksBrowser, organization);

        var found = Assert.Single(Items(await requester.ReadAsync("assets/lookup?search=p-")));
        var list = await requester.GetAsync("assets");
        var read = await requester.GetAsync($"assets/{own.Id}");

        Assert.Equal(["code", "id", "name", "path"], found.EnumerateObject().Select(field => field.Name).Order());
        Assert.Equal(own.Id, found.GetProperty("id").GetGuid());
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), list.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), read.Refusal);
    }

    [Fact]
    public async Task FiltersNarrowTheListAndTheCriticalOnesHaveTheirOwn()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var pump = await client.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var fan = await client.PostAsync("asset-categories", new { code = "FAN", name = "Fans" });
        var facility = organization.FacilityId;
        var first = await CreateAsync(client, pump.Id, facility, "P-1", "Critical", "SN-100");
        var second = await CreateAsync(client, fan.Id, facility, "F-1", "Low", "SN-200");
        await client.PostAsync($"assets/{second.Id}/operating-status", new { version = 1, status = "Faulty" });

        Assert.Equal([first.Id], await IdsAsync(client, "assets?search=sn-1"));
        Assert.Equal([second.Id], await IdsAsync(client, $"assets?categoryId={fan.Id}"));
        Assert.Equal([second.Id], await IdsAsync(client, "assets?operatingStatus=Faulty"));
        Assert.Equal([first.Id], await IdsAsync(client, "assets?criticality=Critical"));
        Assert.Equal([first.Id], await IdsAsync(client, "assets/critical"));
        Assert.Empty(await IdsAsync(client, "assets?active=false"));
        Assert.Empty(await IdsAsync(client, "assets?search=%25"));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static JsonElement.ArrayEnumerator Items(JsonElement page) => page.GetProperty("items").EnumerateArray();

    private static async Task<IEnumerable<Guid>> IdsAsync(OrganizationClient client, string path) =>
        Items(await client.ReadAsync(path)).Select(item => item.GetProperty("id").GetGuid());

    private static Task<Answer> CreateAsync(
        OrganizationClient client, Guid categoryId, Guid facilityId, string code, string criticality = "Low",
        string? serialNumber = null) =>
        client.PostAsync("assets", new { code, name = code, categoryId, facilityId, criticality, serialNumber });
}
