using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class OrganizationAccessTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task AMemberReadsTheOrganizationAndTheOwnPermissions()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var email = $"planner@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Planner);
        using var browser = await SignInAsync(api, organization, email);

        var read = await browser.GetJsonAsync($"/api/v1/orgs/{organization.Id}");
        var access = await browser.GetJsonAsync($"/api/v1/orgs/{organization.Id}/access");

        Assert.Equal(organization.Slug, read.GetProperty("slug").GetString());
        Assert.Equal("Example", read.GetProperty("name").GetString());
        var permissions = access.EnumerateArray().ToDictionary(
            row => row.GetProperty("permission").GetString()!, row => row.GetProperty("facilityIds"));
        Assert.Equal(
            organization.FacilityId, Assert.Single(permissions["ManageAssets"].EnumerateArray()).GetGuid());
        Assert.DoesNotContain("ManageMembers", permissions.Keys);
    }

    [Fact]
    public async Task AnAdministratorHasTheWholeOrganization()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization, organization.AdminEmail);

        var access = await browser.GetJsonAsync($"/api/v1/orgs/{organization.Id}/access");

        Assert.Equal(Enum.GetValues<Permission>().Length, access.GetArrayLength());
        Assert.All(access.EnumerateArray(), row =>
            Assert.Equal(JsonValueKind.Null, row.GetProperty("facilityIds").ValueKind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/access")]
    public async Task AForeignOrganizationLooksLikeAnUnknownOne(string path)
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var foreign = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization, organization.AdminEmail);

        foreach (var id in new[] { foreign.Id, Guid.NewGuid() })
        {
            using var response = await browser.GetAsync($"/api/v1/orgs/{id}{path}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("not_found", await BrowserClient.ReadCodeAsync(response));
        }
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task<BrowserClient> SignInAsync(ApiHost api, TestOrganization organization, string email)
    {
        var browser = api.CreateBrowser();
        using var response = await browser.SignInAsync(organization.Slug, email, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return browser;
    }
}
