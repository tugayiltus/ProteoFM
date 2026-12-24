using System.Net;
using Microsoft.Extensions.Configuration;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ProviderAdministrationTests(DatabaseFixture database) : IDisposable
{
    private const string Discover = "/api/v1/auth/providers/discover";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private readonly OidcIssuer issuer = new("first");
    private readonly OidcIssuer other = new("second");

    [Fact]
    public async Task SecretIsNeverShownOrStoredInPlainText()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var id = await admin.AddAsync(ProviderAdmin.Describe(issuer));

        var view = await admin.ReadAsync(id);
        var events = await admin.Browser.GetJsonAsync($"{admin.Path}/{id}/events");
        var stored = (byte[])(await organization.ExecuteAsync(
            "SELECT protected_secret FROM identity.auth_providers WHERE id = $1", id))!;

        Assert.True(view.GetProperty("hasSecret").GetBoolean());
        Assert.DoesNotContain(issuer.ClientSecret, view.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(issuer.ClientSecret, events.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(-1, stored.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(issuer.ClientSecret)));
        Assert.Equal(3, events.GetArrayLength());
    }

    [Fact]
    public async Task OnlyTheTestedConfigurationCanBeEnabled()
    {
        await using var api = CreateApi();
        var admin = await ProviderAdmin.SignInAsync(api, await TestOrganization.CreateAsync(database));
        var id = await admin.CreateAsync(ProviderAdmin.Describe(issuer));

        await AssertCodeAsync(admin.EnableAsync(id), HttpStatusCode.Conflict, "provider.not_tested");
        await admin.ActivateAsync(id);
        using var renamed = await admin.Browser.PutAsync($"{admin.Path}/{id}", Change(issuer.Issuer, 1));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);

        var view = await admin.ReadAsync(id);
        Assert.False(view.GetProperty("isEnabled").GetBoolean());
        Assert.False(view.GetProperty("isTested").GetBoolean());
        Assert.Equal(2, view.GetProperty("revision").GetInt32());
        await AssertCodeAsync(admin.EnableAsync(id), HttpStatusCode.Conflict, "provider.not_tested");
        await AssertCodeAsync(
            admin.Browser.PutAsync($"{admin.Path}/{id}", Change(issuer.Issuer, 1)),
            HttpStatusCode.Conflict, "version.conflict");
    }

    [Fact]
    public async Task SecretIsClearedWhenItWouldGoToAnotherTarget()
    {
        await using var api = CreateApi();
        var admin = await ProviderAdmin.SignInAsync(api, await TestOrganization.CreateAsync(database));
        var id = await admin.CreateAsync(ProviderAdmin.Describe(issuer));

        using var same = await admin.Browser.PutAsync($"{admin.Path}/{id}", Change(issuer.Issuer, 1));
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.True((await admin.ReadAsync(id)).GetProperty("hasSecret").GetBoolean());
        using var moved = await admin.Browser.PutAsync($"{admin.Path}/{id}", Change(other.Issuer, 2));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.False((await admin.ReadAsync(id)).GetProperty("hasSecret").GetBoolean());
    }

    [Fact]
    public async Task TestNamesTheProblemWithoutTheSecret()
    {
        await using var api = CreateApi();
        var admin = await ProviderAdmin.SignInAsync(api, await TestOrganization.CreateAsync(database));
        var id = await admin.CreateAsync(ProviderAdmin.Describe(issuer, secret: "wrong-secret"));

        await AssertTestAsync("client_rejected");
        issuer.IsOffline = true;
        await AssertTestAsync("unreachable");
        issuer.IsOffline = false;
        issuer.ClaimedIssuer = "https://other.test";
        await AssertTestAsync("issuer_mismatch");
        issuer.ClaimedIssuer = null;
        issuer.RedirectMetadataTo = "https://internal.test/";
        await AssertTestAsync("unreachable");
        issuer.RedirectMetadataTo = null;
        issuer.ClaimedTokenEndpoint = "https://internal.test/token";
        await AssertTestAsync("destination_not_approved");

        async Task AssertTestAsync(string code)
        {
            var result = await admin.TestAsync(id);
            Assert.False(result.GetProperty("passed").GetBoolean());
            Assert.Equal(code, result.GetProperty("code").GetString());
            Assert.DoesNotContain("wrong-secret", result.GetRawText(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://localhost/issuer")]
    [InlineData("https://not-approved.test")]
    [InlineData("http://not-encrypted.test")]
    [InlineData("not an address")]
    public async Task IssuerOutsideTheApprovedDestinationsIsRefused(string address)
    {
        await using var api = CreateApi();
        var admin = await ProviderAdmin.SignInAsync(api, await TestOrganization.CreateAsync(database));

        await AssertCodeAsync(
            admin.Browser.PostAsync(admin.Path, new
            {
                kind = "Oidc",
                name = "Bad",
                settings = new { oidc = new { issuer = address, clientId = "c" } },
                secret = "s",
            }),
            HttpStatusCode.BadRequest, "validation.failed");
    }

    [Fact]
    public async Task OnlyAdministratorsOfTheOrganizationManageProviders()
    {
        await using var api = CreateApi();
        var (organization, foreign) =
            (await TestOrganization.CreateAsync(database), await TestOrganization.CreateAsync(database));
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var outsider = await ProviderAdmin.SignInAsync(api, foreign);
        var id = await admin.CreateAsync(ProviderAdmin.Describe(issuer));
        var email = $"planner@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Planner);
        using var planner = api.CreateBrowser();
        using var signedIn = await planner.SignInAsync(organization.Slug, email, TestOrganization.Password);

        await AssertCodeAsync(planner.GetAsync(admin.Path), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertCodeAsync(
            planner.PostAsync(admin.Path, ProviderAdmin.Describe(other)), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertCodeAsync(outsider.Browser.GetAsync(admin.Path), HttpStatusCode.NotFound, "not_found");
        await AssertCodeAsync(
            outsider.Browser.GetAsync($"{outsider.Path}/{id}"), HttpStatusCode.NotFound, "not_found");
        await AssertCodeAsync(
            outsider.Browser.PostAsync($"{outsider.Path}/{id}/test", new { }), HttpStatusCode.NotFound, "not_found");
        Assert.Equal(0, (await outsider.Browser.GetJsonAsync(outsider.Path)).GetArrayLength());
    }

    [Fact]
    public async Task OneIssuerIsConfiguredOncePerOrganization()
    {
        await using var api = CreateApi();
        var admin = await ProviderAdmin.SignInAsync(api, await TestOrganization.CreateAsync(database));
        await admin.CreateAsync(ProviderAdmin.Describe(issuer));

        await AssertCodeAsync(
            admin.Browser.PostAsync(admin.Path, ProviderAdmin.Describe(issuer)),
            HttpStatusCode.Conflict, "provider.duplicate");
    }

    [Fact]
    public async Task VerifiedDomainRoutesToItsProvidersAndNeverTellsWhoExists()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var first = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        var second = await admin.AddAsync(ProviderAdmin.Describe(other));
        var domain = $"{organization.Slug}.test";
        await AddDomainAsync(first, domain, isDefault: false);
        await AddDomainAsync(second, domain, isDefault: true);
        using var visitor = api.CreateBrowser();

        // Nobody has proved yet that the organization owns the domain.
        Assert.Empty(await DiscoverAsync(organization.AdminEmail));
        Assert.Equal(1, await VerifyAsync(organization, "x.test"));
        Assert.Equal(0, await VerifyAsync(organization, domain));

        Assert.Equal([second, first], await DiscoverAsync(organization.AdminEmail));
        Assert.Equal([second, first], await DiscoverAsync($"nobody@{domain}"));
        Assert.Empty(await DiscoverAsync("nobody@elsewhere.test"));
        using var unknown = await visitor.PostAsync(Discover, new { organization = "no-such-organization" });
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);

        async Task<List<Guid>> DiscoverAsync(string email)
        {
            using var response = await visitor.PostAsync(Discover, new { organization = organization.Slug, email });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var body = System.Text.Json.JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return [.. body.RootElement.GetProperty("providers").EnumerateArray()
                .Select(row => row.GetProperty("id").GetGuid())];
        }

        async Task AddDomainAsync(Guid id, string name, bool isDefault)
        {
            using var response = await admin.Browser.PutAsync($"{admin.Path}/{id}/domains/{name}", new { isDefault });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }

    [Fact]
    public async Task DomainHasOneDefaultProvider()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var first = await admin.CreateAsync(ProviderAdmin.Describe(issuer));
        var second = await admin.CreateAsync(ProviderAdmin.Describe(other));
        using var added = await admin.Browser.PutAsync(
            $"{admin.Path}/{first}/domains/example.test", new { isDefault = true });
        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);

        await AssertCodeAsync(
            admin.Browser.PutAsync($"{admin.Path}/{second}/domains/example.test", new { isDefault = true }),
            HttpStatusCode.Conflict, "provider.domain_has_default");
        await AssertCodeAsync(
            admin.Browser.PutAsync($"{admin.Path}/{second}/domains/not%20a%20domain", new { isDefault = false }),
            HttpStatusCode.BadRequest, "validation.failed");
    }

    public void Dispose()
    {
        issuer.Dispose();
        other.Dispose();
        Directory.Delete(keys, recursive: true);
    }

    private async Task<int> VerifyAsync(TestOrganization organization, string domain)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(database.OwnerSettings).Build();
        return await MigratorCli.RunAsync(
            ["verify-domain", "--slug", organization.Slug, "--domain", domain], configuration, TextReader.Null,
            TextWriter.Null, TestContext.Current.CancellationToken);
    }

    private static object Change(string address, int revision) => new
    {
        name = "Renamed",
        settings = new { oidc = new { issuer = address, clientId = OidcIssuer.ClientId } },
        revision,
    };

    private static async Task AssertCodeAsync(Task<HttpResponseMessage> request, HttpStatusCode status, string code)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, await BrowserClient.ReadCodeAsync(response));
    }

    private ApiHost CreateApi() => new(database, keys) { Issuers = [issuer, other] };
}
