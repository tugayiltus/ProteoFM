using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>An organization administrator who manages identity providers through the API.</summary>
public sealed class ProviderAdmin(BrowserClient browser, TestOrganization organization)
{
    public string Path { get; } = $"/api/v1/orgs/{organization.Id}/auth-providers";

    public string LinkRequests { get; } = $"/api/v1/orgs/{organization.Id}/link-requests";

    public BrowserClient Browser => browser;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<ProviderAdmin> SignInAsync(ApiHost api, TestOrganization organization)
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(organization);
        var browser = api.CreateBrowser();
        using var response = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return new ProviderAdmin(browser, organization);
    }

    public static object Describe(OidcIssuer issuer, string? secret = null, int? sessionMinutes = null)
    {
        ArgumentNullException.ThrowIfNull(issuer);
        return new
        {
            kind = "Oidc",
            name = "Company sign-in",
            settings = new { sessionMinutes, oidc = new { issuer = issuer.Issuer, clientId = OidcIssuer.ClientId } },
            secret = secret ?? issuer.ClientSecret,
        };
    }

    public async Task<Guid> CreateAsync(object provider)
    {
        using var response = await browser.PostAsync(Path, provider);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    public async Task<JsonElement> TestAsync(Guid id, object? sample = null)
    {
        using var response = await browser.PostAsync($"{Path}/{id}/test", sample ?? new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    public Task<HttpResponseMessage> EnableAsync(Guid id) => browser.PostAsync($"{Path}/{id}/enable");

    /// <summary>Creates, tests and enables a provider.</summary>
    public async Task<Guid> AddAsync(object provider)
    {
        var id = await CreateAsync(provider);
        await ActivateAsync(id);
        return id;
    }

    public async Task ActivateAsync(Guid id)
    {
        var result = await TestAsync(id);
        Assert.True(result.GetProperty("passed").GetBoolean(), result.ToString());
        using var enabled = await EnableAsync(id);
        Assert.Equal(HttpStatusCode.NoContent, enabled.StatusCode);
    }

    public Task<JsonElement> ReadAsync(Guid id) => browser.GetJsonAsync($"{Path}/{id}");

    /// <summary>Links the only waiting identity to a member.</summary>
    public async Task ApproveAsync(string memberEmail)
    {
        var request = (await browser.GetJsonAsync(LinkRequests)).EnumerateArray().Single().GetProperty("id").GetGuid();
        using var approved = await browser.PostAsync($"{LinkRequests}/{request}/approve", new { email = memberEmail });
        Assert.Equal(HttpStatusCode.NoContent, approved.StatusCode);
    }
}
