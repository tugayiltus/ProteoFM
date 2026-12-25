using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class SettingsTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task AnAdministratorChangesTheSettings()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var before = await client.ReadAsync("settings");
        var version = before.GetProperty("version").GetInt32();
        object Change(string? name, string? defaultLocale, string? timeZone) =>
            new { name, defaultLocale, timeZone, version };

        var invalid = await client.PutAsync("settings", Change(" ", "xx", "Mars/Base"));
        var changed = await client.PutAsync("settings", Change(" New name ", "tr", "Europe/Istanbul"));
        var late = await client.PutAsync("settings", Change("Late", "en", "UTC"));
        var after = await client.ReadAsync("settings");

        Assert.Equal(["defaultLocale", "name", "timeZone"], invalid.Fields.Order());
        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), late.Refusal);
        Assert.Equal("New name", after.GetProperty("name").GetString());
        Assert.Equal("tr", after.GetProperty("defaultLocale").GetString());
        Assert.Equal("Europe/Istanbul", after.GetProperty("timeZone").GetString());
        Assert.Equal(organization.Slug, after.GetProperty("slug").GetString());
    }

    [Fact]
    public async Task OthersReadTheSettingsOnly()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        await new OrganizationClient(browser, organization).AddMemberAsync("site", Role.FacilityAdmin);
        using var siteBrowser = await api.SignInAsync(organization, $"site@{organization.Slug}.test");
        var site = new OrganizationClient(siteBrowser, organization);
        var forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal(HttpStatusCode.OK, (await site.GetAsync("settings")).Status);
        Assert.Equal(forbidden, (await site.GetAsync("settings/setup-steps")).Refusal);
        Assert.Equal(forbidden, (await site.PutAsync(
            "settings", new { name = "N", defaultLocale = "en", timeZone = "UTC", version = 1 })).Refusal);
    }

    [Fact]
    public async Task ASetupStepIsDoneWhenItsDataExists()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);

        var before = await DoneAsync(client);
        await client.PostAsync(
            "locations", new { kind = "Building", parentId = organization.FacilityId, code = "B", name = "B" });
        await client.AddMemberAsync("site", Role.FacilityAdmin);
        var category = await client.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        await client.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = organization.FacilityId,
            criticality = "Low",
        });
        var after = await DoneAsync(client);

        Assert.Empty(before);
        Assert.Equal(["Locations", "Members", "Categories", "Assets"], after);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task<IReadOnlyList<string?>> DoneAsync(OrganizationClient client) =>
    [
        .. (await client.ReadAsync("settings/setup-steps")).EnumerateArray()
            .Where(step => step.GetProperty("isDone").GetBoolean())
            .Select(step => step.GetProperty("step").GetString()),
    ];
}
