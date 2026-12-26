using System.Globalization;
using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class LocalSignInTests(DatabaseFixture database) : IDisposable
{
    private const string Me = "/api/v1/me";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task EmergencyAdministratorSignsInWithoutAnExternalService()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();

        using var response = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var me = await browser.GetJsonAsync(Me);
        Assert.Equal(organization.AdminEmail, me.GetProperty("user").GetProperty("email").GetString());
        Assert.Equal(organization.Id, me.GetProperty("organization").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task SessionCookieIsHiddenFromScriptsAndOtherSites()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();

        using var response = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith(BrowserClient.SessionCookie, StringComparison.Ordinal)).ToUpperInvariant();
        Assert.Contains("; SECURE", cookie, StringComparison.Ordinal);
        Assert.Contains("; HTTPONLY", cookie, StringComparison.Ordinal);
        Assert.Contains("; SAMESITE=LAX", cookie, StringComparison.Ordinal);
        Assert.Contains("; PATH=/", cookie, StringComparison.Ordinal);
        Assert.DoesNotContain("DOMAIN=", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryRejectedSignInLooksTheSame()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        (string Slug, string Email, string Password)[] attempts =
        [
            (organization.Slug, organization.AdminEmail, "wrong-password-here"),
            (organization.Slug, "nobody@example.test", TestOrganization.Password),
            ("no-such-organization", organization.AdminEmail, TestOrganization.Password),
            (organization.Slug, other.AdminEmail, TestOrganization.Password),
            ($"{organization.Slug}\0", organization.AdminEmail, TestOrganization.Password),
            (organization.Slug, $"{organization.AdminEmail}\0", TestOrganization.Password),
        ];

        foreach (var (slug, email, password) in attempts)
        {
            using var browser = api.CreateBrowser();
            using var response = await browser.SignInAsync(slug, email, password);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("auth.invalid_credentials", await BrowserClient.ReadCodeAsync(response));
            Assert.Null(browser.SessionKey);
        }
    }

    [Fact]
    public async Task WriteWithoutAntiforgeryTokenIsRejected()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();

        using var response = await browser.PostWithoutTokenAsync("/api/v1/auth/local/sign-in", new
        {
            organization = organization.Slug,
            email = organization.AdminEmail,
            password = TestOrganization.Password,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("antiforgery.invalid", await BrowserClient.ReadCodeAsync(response));
        Assert.Null(browser.SessionKey);
    }

    [Fact]
    public async Task ParallelWrongPasswordsLockTheAccount()
    {
        const int AttemptsBeforeLockout = 5;
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);

        await Task.WhenAll(Enumerable.Range(0, AttemptsBeforeLockout).Select(async _ =>
        {
            using var attacker = api.CreateBrowser();
            using var rejected = await attacker.SignInAsync(
                organization.Slug, organization.AdminEmail, "wrong-password-here");
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        }));

        using var browser = api.CreateBrowser();
        using var response = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TooManyAttemptsFromOneAddressAreLimited()
    {
        await using var api = new ApiHost(database, keys, signInsPerMinute: 1);
        using var browser = api.CreateBrowser();
        using var first = await browser.SignInAsync("no-such-organization", "a@example.test", "x");

        using var second = await browser.SignInAsync("no-such-organization", "b@example.test", "x");

        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.Equal("rate_limited", await BrowserClient.ReadCodeAsync(second));
        Assert.True(second.Headers.RetryAfter?.Delta > TimeSpan.Zero);
    }

    [Theory]
    [InlineData(ApiHost.GatewayAddress, HttpStatusCode.Unauthorized)]
    [InlineData("127.0.0.1", HttpStatusCode.TooManyRequests)]
    public async Task OnlyTheGatewayMayNameTheClientAddress(string peer, HttpStatusCode expected)
    {
        await using var api = new ApiHost(database, keys, signInsPerMinute: 1) { PeerAddress = peer };
        using var browser = api.CreateBrowser();

        browser.ForwardedFor = "198.51.100.1";
        using var first = await browser.SignInAsync("no-such-organization", "a@example.test", "x");
        browser.ForwardedFor = "198.51.100.2";
        using var second = await browser.SignInAsync("no-such-organization", "a@example.test", "x");

        Assert.Equal(expected, second.StatusCode);
    }

    [Fact]
    public async Task TurkishCultureDoesNotChangeTheEmailLookup()
    {
        var culture = CultureInfo.DefaultThreadCurrentCulture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        try
        {
            var organization = await TestOrganization.CreateAsync(database);
            var email = $"ilker.i@{organization.Slug}.test";
            await organization.AddMemberAsync(email, Role.Planner);
            await using var api = new ApiHost(database, keys);
            using var browser = api.CreateBrowser();

            using var response = await browser.SignInAsync(
                organization.Slug, email.ToUpperInvariant(), TestOrganization.Password);

            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
        finally
        {
            CultureInfo.DefaultThreadCurrentCulture = culture;
        }
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);
}
