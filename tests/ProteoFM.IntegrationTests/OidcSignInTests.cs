using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class OidcSignInTests(DatabaseFixture database) : IDisposable
{
    private const string Me = "/api/v1/me";
    private const string Profile = "/api/v1/profile";
    private const string OwnIdentities = $"{Profile}/identities";
    private const string PersonalData = "/profile/data";
    private const string Reauthenticate = "auth.reauthentication_required";
    private static readonly Credentials Proof = new(TestOrganization.Password, null, null);
    private const string Failed = "/sign-in?error=auth.federation_failed";
    private const string Unavailable = "/sign-in?error=auth.provider_unavailable";
    // Long enough for a request that does not wait to finish.
    private static readonly TimeSpan LockObservation = TimeSpan.FromSeconds(2);
    private const string NotLinked = "/sign-in?error=auth.identity_not_linked";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private readonly OidcIssuer issuer = new("first");
    private readonly OidcIssuer other = new("second");

    [Fact]
    public async Task ApprovedIdentitySignsInAndReusesTheSessionAtTheIssuer()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        var email = $"pat@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Technician);
        issuer.SignIn(new OidcPerson("pat", email));
        using var browser = api.CreateBrowser();

        Assert.Equal(NotLinked, await SignInAsync(browser, provider, issuer));
        Assert.Null(browser.SessionKey);
        await admin.ApproveAsync(email);
        Assert.Equal("/", await SignInAsync(browser, provider, issuer));

        Assert.Equal(email, await ReadEmailAsync(browser));
        Assert.Equal(1, issuer.PasswordPrompts);
    }

    [Fact]
    public async Task SameAddressAtTheIssuerNeverLinksByItself()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        issuer.SignIn(new OidcPerson("stranger", organization.AdminEmail));
        using var browser = api.CreateBrowser();

        Assert.Equal(NotLinked, await SignInAsync(browser, provider, issuer));
        Assert.Equal(NotLinked, await SignInAsync(browser, provider, issuer));

        Assert.Null(browser.SessionKey);
        Assert.Equal(1, (await admin.Browser.GetJsonAsync(admin.LinkRequests)).GetArrayLength());
    }

    [Fact]
    public async Task RolesAndGroupsOfTheIssuerGiveNoRights()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var before = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);
        string[] titles = ["admin", "realm-admin", "OrgAdmin", nameof(Role.OrgAdmin)];
        issuer.Tamper = claims =>
        {
            claims["groups"] = titles;
            claims["roles"] = titles;
            claims["role"] = nameof(Role.OrgAdmin);
            claims["realm_access"] = new Dictionary<string, object> { ["roles"] = titles };
        };
        using var after = api.CreateBrowser();

        Assert.Equal("/", await SignInAsync(after, provider, issuer));

        Assert.Equal(await ReadPermissionsAsync(before), await ReadPermissionsAsync(after));
        using var refused = await after.GetAsync(admin.Path);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task SameSubjectAtTwoIssuersIsTwoPeople()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var (first, second) = ($"first@{organization.Slug}.test", $"second@{organization.Slug}.test");
        using var firstBrowser = await LinkAsync(api, admin, organization, issuer, first);
        using var secondBrowser = await LinkAsync(api, admin, organization, other, second);

        Assert.Equal(first, await ReadEmailAsync(firstBrowser));
        Assert.Equal(second, await ReadEmailAsync(secondBrowser));
    }

    [Fact]
    public async Task OneAddressInTwoOrganizationsKeepsItsRolesApart()
    {
        await using var api = CreateApi();
        var (left, right) = (await TestOrganization.CreateAsync(database), await TestOrganization.CreateAsync(database));
        var email = $"shared@{left.Slug}.test";
        await right.AddMemberAsync(email, Role.OrgAdmin);
        using var leftBrowser = await LinkAsync(
            api, await ProviderAdmin.SignInAsync(api, left), left, issuer, email);
        var rightAdmin = await ProviderAdmin.SignInAsync(api, right);
        var rightProvider = await rightAdmin.AddAsync(ProviderAdmin.Describe(issuer));
        using var rightBrowser = api.CreateBrowser();

        // The link in one organization means nothing in the other one.
        Assert.Equal(NotLinked, await SignInAsync(rightBrowser, rightProvider, issuer));
        await rightAdmin.ApproveAsync(email);
        Assert.Equal("/", await SignInAsync(rightBrowser, rightProvider, issuer));

        using var refused = await leftBrowser.GetAsync($"/api/v1/orgs/{left.Id}/auth-providers");
        using var allowed = await rightBrowser.GetAsync($"/api/v1/orgs/{right.Id}/auth-providers");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        using var foreign = await rightBrowser.GetAsync($"/api/v1/orgs/{left.Id}/auth-providers");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
    }

    [Theory]
    [InlineData("iss", "https://other.test")]
    [InlineData("aud", "another-client")]
    [InlineData("nonce", "another-nonce")]
    [InlineData("exp", 1)]
    [InlineData("sub", "")]
    public async Task TokenWithAWrongClaimIsRejected(string claim, object value)
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        using var next = api.CreateBrowser();
        var provider = await FindProviderAsync(admin);
        issuer.Tamper = claims => claims[claim] = value;

        Assert.Equal(Failed, await SignInAsync(next, provider, issuer));

        Assert.Null(next.SessionKey);
    }

    [Fact]
    public async Task TokenSignedWithAForeignKeyIsRejected()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        using var next = api.CreateBrowser();
        issuer.SignsWithForeignKey = true;

        Assert.Equal(Failed, await SignInAsync(next, await FindProviderAsync(admin), issuer));

        Assert.Null(next.SessionKey);
    }

    [Fact]
    public async Task IssuerMayRotateItsSigningKey()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        using var next = api.CreateBrowser();
        issuer.RotateKey();

        // The first attempt may still meet the old key. It makes the API read the keys again.
        await SignInAsync(next, await FindProviderAsync(admin), issuer);

        Assert.Equal("/", await SignInAsync(next, await FindProviderAsync(admin), issuer));
    }

    [Fact]
    public async Task CallbackWorksOnceAndOnlyInTheBrowserThatStarted()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        using var next = api.CreateBrowser();
        using var attacker = api.CreateBrowser();
        var callback = issuer.Authorize(await ChallengeAsync(next, await FindProviderAsync(admin)));

        Assert.Equal(Failed, await FollowAsync(attacker, callback));
        Assert.Equal("/", await FollowAsync(next, callback));
        Assert.Equal(Failed, await FollowAsync(next, callback));

        Assert.Null(attacker.SessionKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?code=x")]
    [InlineData("?state=x&code=x")]
    [InlineData("?error=access_denied&error_description=%3Cscript%3E")]
    public async Task MalformedCallbackIsRejected(string query)
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        using var browser = api.CreateBrowser();

        Assert.Equal(Failed, await FollowAsync(browser, $"/api/v1/auth/oidc/{provider}/callback{query}"));
    }

    [Fact]
    public async Task CallbackOfOneProviderIsUselessAtAnother()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var first = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        var second = await admin.AddAsync(ProviderAdmin.Describe(other));
        issuer.SignIn(new OidcPerson("pat", "pat@example.test"));
        using var browser = api.CreateBrowser();
        var callback = issuer.Authorize(await ChallengeAsync(browser, first));

        Assert.Equal(Failed, await FollowAsync(browser, callback.Replace($"{first}", $"{second}", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("/profile?tab=1", "/profile?tab=1")]
    [InlineData("https://evil.test/", "/")]
    [InlineData("//evil.test/", "/")]
    [InlineData("/\\evil.test/", "/")]
    public async Task ReturnAddressStaysOnThisSite(string requested, string expected)
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        using var next = api.CreateBrowser();

        Assert.Equal(expected, await SignInAsync(next, await FindProviderAsync(admin), issuer, requested));
    }

    [Fact]
    public async Task OfflineIssuerStopsNeitherLocalSignInNorOtherProviders()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var offline = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        using var working = await LinkAsync(api, admin, organization, other, $"pat@{organization.Slug}.test");
        issuer.IsOffline = true;
        // Another instance has not read the metadata of the issuer yet.
        await using var replica = CreateApi();
        using var browser = replica.CreateBrowser();

        Assert.Equal(Unavailable, await FollowAsync(browser, $"/api/v1/auth/oidc/{offline}/challenge"));

        using var emergency = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, emergency.StatusCode);
    }

    [Fact]
    public async Task RotatedSecretWorksOnEveryInstanceWithoutARestart()
    {
        await using var api = CreateApi();
        await using var replica = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var first = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);
        using var browser = replica.CreateBrowser();
        Assert.Equal("/", await SignInAsync(browser, provider, issuer));
        var pending = issuer.Authorize(await ChallengeAsync(browser, provider));

        issuer.ClientSecret = "rotated-secret";
        using var changed = await admin.Browser.PutAsync($"{admin.Path}/{provider}", new
        {
            name = "Company sign-in",
            settings = new { oidc = new { issuer = issuer.Issuer, clientId = OidcIssuer.ClientId } },
            secret = issuer.ClientSecret,
            revision = 1,
        });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(Unavailable, await FollowAsync(browser, $"/api/v1/auth/oidc/{provider}/challenge"));
        await admin.ActivateAsync(provider);

        // A sign-in that began with the old configuration cannot finish with the new one.
        Assert.Equal(Failed, await FollowAsync(browser, pending));
        using var next = replica.CreateBrowser();
        Assert.Equal("/", await SignInAsync(next, provider, issuer));
    }

    [Fact]
    public async Task ProviderDisabledDuringASignInRefusesIt()
    {
        await using var api = CreateApi();
        await using var replica = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var signedIn = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);
        using var browser = replica.CreateBrowser();
        var callback = issuer.Authorize(await ChallengeAsync(browser, provider));

        using var disabled = await admin.Browser.PostAsync($"{admin.Path}/{provider}/disable");
        Assert.Equal(HttpStatusCode.NoContent, disabled.StatusCode);

        Assert.StartsWith("/sign-in?error=", await FollowAsync(browser, callback), StringComparison.Ordinal);
        Assert.Null(browser.SessionKey);
        // Running sessions end only when an administrator ends them.
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(signedIn));
        using var ended = await admin.Browser.PostAsync($"{admin.Path}/{provider}/end-sessions");
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(signedIn));
    }

    [Fact]
    public async Task RevokedMembershipRefusesALinkedIdentity()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var email = $"pat@{organization.Slug}.test";
        using var browser = await LinkAsync(api, admin, organization, issuer, email);

        await organization.DeactivateMemberAsync(email);

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
        using var next = api.CreateBrowser();
        Assert.StartsWith(
            "/sign-in?error=", await SignInAsync(next, await FindProviderAsync(admin), issuer), StringComparison.Ordinal);
        Assert.Null(next.SessionKey);
    }

    [Fact]
    public async Task ProviderShortensTheSession()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(
            api, admin, organization, issuer, $"pat@{organization.Slug}.test", sessionMinutes: 30);

        api.Clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(browser));
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task AProviderCannotLengthenTheLimitOfTheInstallation()
    {
        await using var api = new ApiHost(database, keys)
        {
            Issuers = [issuer],
            Settings = new Dictionary<string, string?>
            {
                ["Session:IdleMinutes"] = "20",
                ["Session:AbsoluteMinutes"] = "20",
            },
        };
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(
            api, admin, organization, issuer, $"pat@{organization.Slug}.test", sessionMinutes: 60);

        api.Clock.Advance(TimeSpan.FromMinutes(12));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(browser));
        api.Clock.Advance(TimeSpan.FromMinutes(9));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task SignOutNamesTheLogoutAddressOfTheIssuer()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");

        using var response = await browser.PostAsync($"/api/v1/auth/oidc/{await FindProviderAsync(admin)}/logout");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.StartsWith(
            $"{issuer.Issuer}/logout?", body.RootElement.GetProperty("logoutUrl").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task AccountNamesTheProviderOfTheSession()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");

        var provider = (await browser.GetJsonAsync(Me)).GetProperty("provider");

        Assert.Equal(await FindProviderAsync(admin), provider.GetProperty("id").GetGuid());
        Assert.Equal("Oidc", provider.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, (await admin.Browser.GetJsonAsync(Me)).GetProperty("provider").ValueKind);
    }

    [Fact]
    public async Task IssuerEndsTheSessionThroughTheBackChannel()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);
        var person = issuer.Session!;

        string[] invalid =
        [
            "not-a-token",
            TokenOf(issuer, person, claims => claims["nonce"] = "n"),
            TokenOf(issuer, person, claims => claims.Remove("events")),
            TokenOf(issuer, person, claims => claims["aud"] = "another-client"),
            TokenOf(issuer, person, claims => claims["iss"] = other.Issuer),
            TokenOf(other, person, claims => claims["iss"] = issuer.Issuer),
        ];
        foreach (var token in invalid)
        {
            Assert.Equal(HttpStatusCode.BadRequest, await LogOutAsync(api, provider, token));
        }

        var stranger = new OidcPerson("stranger", "stranger@example.test");
        Assert.Equal(HttpStatusCode.OK, await LogOutAsync(api, provider, TokenOf(issuer, stranger)));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(browser));
        Assert.Equal(HttpStatusCode.OK, await LogOutAsync(api, provider, TokenOf(issuer, person)));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));

        // The provider and the installation have the same time, also when the test needs longer than the tolerance.
        string TokenOf(OidcIssuer from, OidcPerson about, Action<Dictionary<string, object>>? change = null) =>
            from.CreateLogoutToken(about, claims =>
            {
                claims["iat"] = api.Clock.GetUtcNow().ToUnixTimeSeconds();
                change?.Invoke(claims);
            });
    }

    [Fact]
    public async Task SignedInMemberLinksTheirOwnIdentityWithTheirPassword()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        issuer.SignIn(new OidcPerson("boss", "boss@elsewhere.test"));
        var link = $"/api/v1/profile/identities/{provider}";

        using var refused = await admin.Browser.PostAsync(link, new { password = "wrong" });
        Assert.Equal("auth.verification_failed", await BrowserClient.ReadCodeAsync(refused));
        var callback = issuer.Authorize(await StartLinkAsync(admin.Browser, provider));
        Assert.Equal("/profile/security", await FollowAsync(admin.Browser, callback));

        using var next = api.CreateBrowser();
        Assert.Equal("/", await SignInAsync(next, provider, issuer));
        Assert.Equal(organization.AdminEmail, await ReadEmailAsync(next));
    }

    [Fact]
    public async Task LinkStartedInOneSessionCannotFinishInAnother()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        issuer.SignIn(new OidcPerson("boss", "boss@elsewhere.test"));
        var callback = issuer.Authorize(await StartLinkAsync(admin.Browser, provider));

        // The browser is the same, but somebody else has signed in meanwhile.
        var email = $"pat@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Technician);
        using var signedIn = await admin.Browser.SignInAsync(organization.Slug, email, TestOrganization.Password);

        Assert.Equal(
            "/profile/security?error=auth.federation_failed", await FollowAsync(admin.Browser, callback));
        Assert.Equal(0, (await admin.Browser.GetJsonAsync(OwnIdentities)).GetArrayLength());
    }

    [Fact]
    public async Task IdentityOfOneMemberCannotBeLinkedToAnother()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var email = $"pat@{organization.Slug}.test";
        using var pat = await LinkAsync(api, admin, organization, issuer, email);
        var provider = await FindProviderAsync(admin);

        var callback = issuer.Authorize(await StartLinkAsync(admin.Browser, provider));

        Assert.Equal(
            "/profile/security?error=auth.identity_linked_elsewhere", await FollowAsync(admin.Browser, callback));
        using var next = api.CreateBrowser();
        Assert.Equal("/", await SignInAsync(next, provider, issuer));
        Assert.Equal(email, await ReadEmailAsync(next));
    }

    [Fact]
    public async Task UnlinkedIdentityLosesItsSessionsAndCannotSignIn()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);
        var identity = (await browser.GetJsonAsync(OwnIdentities)).EnumerateArray().Single()
            .GetProperty("id").GetGuid();

        using var foreign = await admin.Browser.DeleteAsync($"{OwnIdentities}/{identity}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var unlinked = await browser.DeleteAsync($"{OwnIdentities}/{identity}");
        Assert.Equal(HttpStatusCode.NoContent, unlinked.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
        Assert.Equal(NotLinked, await SignInAsync(browser, provider, issuer));
    }

    [Fact]
    public async Task UnlinkingEndsSessionsThatStartedThroughAReplacedProvider()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var first = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        using var moved = await admin.Browser.PutAsync($"{admin.Path}/{await FindProviderAsync(admin)}", new
        {
            name = "Moved",
            settings = new { oidc = new { issuer = other.Issuer, clientId = OidcIssuer.ClientId } },
            secret = other.ClientSecret,
            revision = 1,
        });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var replacement = await admin.AddAsync(ProviderAdmin.Describe(issuer));
        using var browser = api.CreateBrowser();
        Assert.Equal("/", await SignInAsync(browser, replacement, issuer));
        var identity = (await browser.GetJsonAsync(OwnIdentities)).EnumerateArray().Single()
            .GetProperty("id").GetGuid();

        using var unlinked = await browser.DeleteAsync($"{OwnIdentities}/{identity}");

        Assert.Equal(HttpStatusCode.NoContent, unlinked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
    }

    [Fact]
    public async Task SignInWaitsForAnUnlinkThatIsNotFinished()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var linked = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var unlink = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await RunAsync(connection, "DELETE FROM identity.external_identities WHERE tenant_id = $1", organization.Id);
        using var browser = api.CreateBrowser();

        var signIn = SignInAsync(browser, provider, issuer);
        await Task.WhenAny(signIn, Task.Delay(LockObservation, TestContext.Current.CancellationToken));
        Assert.False(signIn.IsCompleted);
        await unlink.CommitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(NotLinked, await signIn);
    }

    [Fact]
    public async Task UnlinkEndsASessionThatStartsAtTheSameMoment()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var identity = (await browser.GetJsonAsync(OwnIdentities)).EnumerateArray().Single()
            .GetProperty("id").GetGuid();
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var signIn = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await RunAsync(
            connection, "SELECT 1 FROM identity.external_identities WHERE id = $1 FOR SHARE", identity);
        await RunAsync(
            connection,
            "INSERT INTO identity.sessions (id, tenant_id, user_id, provider_id, key_hash, created_at, last_seen_at, "
            + "expires_at) SELECT gen_random_uuid(), tenant_id, user_id, provider_id, sha256(key_hash), created_at, "
            + "last_seen_at, expires_at FROM identity.sessions WHERE tenant_id = $1 AND provider_id IS NOT NULL",
            organization.Id);

        var unlink = browser.DeleteAsync($"{OwnIdentities}/{identity}");
        await Task.WhenAny(unlink, Task.Delay(LockObservation, TestContext.Current.CancellationToken));
        Assert.False(unlink.IsCompleted);
        await signIn.CommitAsync(TestContext.Current.CancellationToken);

        using var response = await unlink;
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.sessions WHERE tenant_id = $1 AND provider_id IS NOT NULL",
            organization.Id));
    }

    [Fact]
    public async Task ProviderOfOneOrganizationCannotAcceptAnInvitationToAnother()
    {
        await using var api = CreateApi();
        var (left, right) = (await TestOrganization.CreateAsync(database), await TestOrganization.CreateAsync(database));
        var email = $"shared@{left.Slug}.test";
        using var federated = await LinkAsync(
            api, await ProviderAdmin.SignInAsync(api, left), left, issuer, email);
        using var admin = await api.SignInAsync(right);
        var invited = await new OrganizationClient(admin, right).PostAsync(
            "invitations", new { email, grants = new[] { new { role = nameof(Role.Requester), facilityId = right.FacilityId } } });
        var code = $"{Guid.NewGuid()}";

        // The new version makes the waiting mail outdated. Otherwise the worker of another test could change the code.
        await right.ExecuteAsync(
            "UPDATE identity.invitations SET code_hash = $1, version = version + 1 WHERE id = $2",
            SHA256.HashData(Encoding.UTF8.GetBytes(code)), invited.Id);
        var answer = new { code };

        using var refused = await federated.PostAsync("/api/v1/invitations/accept", answer);
        using var local = await api.SignInAsync(left, email);
        using var accepted = await local.PostAsync("/api/v1/invitations/accept", answer);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("auth.reauthentication_required", await BrowserClient.ReadCodeAsync(refused));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task ProviderOfOneOrganizationCannotAskToJoinAnother()
    {
        await using var api = CreateApi();
        var (left, right) = (await TestOrganization.CreateAsync(database), await TestOrganization.CreateAsync(database));
        var email = $"shared@{left.Slug}.test";
        using var federated = await LinkAsync(
            api, await ProviderAdmin.SignInAsync(api, left), left, issuer, email);
        using var admin = await api.SignInAsync(right);
        var created = await new OrganizationClient(admin, right).PostAsync(
            "join-links", new { facilityId = right.FacilityId, role = nameof(Role.Requester), validDays = 1, maxUses = 1 });
        var request = new { code = created.Body.GetProperty("address").GetString()!.Split("#code=")[1] };

        using var refused = await federated.PostAsync("/api/v1/join/request", request);
        using var local = await api.SignInAsync(left, email);
        using var filed = await local.PostAsync("/api/v1/join/request", request);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("auth.reauthentication_required", await BrowserClient.ReadCodeAsync(refused));
        Assert.Equal(HttpStatusCode.NoContent, filed.StatusCode);
    }

    [Fact]
    public async Task ProviderOfOneOrganizationNeitherSeesNorChangesAnythingBeyondIt()
    {
        await using var api = CreateApi();
        var (left, right) = (await TestOrganization.CreateAsync(database), await TestOrganization.CreateAsync(database));
        var email = $"shared@{left.Slug}.test";
        using var browser = await LinkAsync(
            api, await ProviderAdmin.SignInAsync(api, left), left, issuer, email);
        var profile = new { displayName = "New name", locale = "tr", timeZone = "Europe/Istanbul", version = 1 };
        using var alone = await browser.PutAsync("/api/v1/profile", profile);
        Assert.Equal(HttpStatusCode.OK, alone.StatusCode);
        await right.AddMemberAsync(email, Role.Requester);

        var seen = (await browser.GetJsonAsync("/api/v1/me")).GetProperty("organizations").EnumerateArray()
            .Select(row => row.GetProperty("id").GetGuid());
        using var changed = await browser.PutAsync("/api/v1/profile", profile with { version = 2 });
        using var language = await browser.PutAsync("/api/v1/profile/language", new { locale = "de" });
        using var member = await browser.PostAsync("/api/v1/auth/organization", new { organizationId = right.Id });
        using var stranger = await browser.PostAsync(
            "/api/v1/auth/organization", new { organizationId = Guid.NewGuid() });

        Assert.Equal([left.Id], seen);
        Assert.Equal("auth.reauthentication_required", await BrowserClient.ReadCodeAsync(language));
        Assert.Equal(HttpStatusCode.Forbidden, changed.StatusCode);
        Assert.Equal("auth.reauthentication_required", await BrowserClient.ReadCodeAsync(changed));
        Assert.Equal(member.StatusCode, stranger.StatusCode);
        Assert.Equal("auth.reauthentication_required", await BrowserClient.ReadCodeAsync(member));
        Assert.Equal("auth.reauthentication_required", await BrowserClient.ReadCodeAsync(stranger));
        using var local = api.CreateBrowser();
        using var signedIn = await local.SignInAsync(left.Slug, email, TestOrganization.Password);
        Assert.Equal(2, (await local.GetJsonAsync("/api/v1/me")).GetProperty("organizations").GetArrayLength());
    }

    [Fact]
    public async Task AdministratorRemovesAnIdentityAndRejectsItsNextRequest()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var email = $"pat@{organization.Slug}.test";
        using var browser = await LinkAsync(api, admin, organization, issuer, email);
        var provider = await FindProviderAsync(admin);
        var identities = $"{admin.Path}/{provider}/identities";
        var identity = (await admin.Browser.GetJsonAsync(identities)).EnumerateArray().Single();
        Assert.Equal(email, identity.GetProperty("email").GetString());

        using var removed = await admin.Browser.DeleteAsync($"{identities}/{identity.GetProperty("id").GetGuid()}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(browser));
        Assert.Equal(NotLinked, await SignInAsync(browser, provider, issuer));

        var request = (await admin.Browser.GetJsonAsync(admin.LinkRequests)).EnumerateArray().Single()
            .GetProperty("id").GetGuid();
        using var rejected = await admin.Browser.PostAsync($"{admin.LinkRequests}/{request}/reject");
        Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);
        using var late = await admin.Browser.PostAsync($"{admin.LinkRequests}/{request}/approve", new { email });
        Assert.Equal(HttpStatusCode.NotFound, late.StatusCode);
        Assert.Equal(NotLinked, await SignInAsync(browser, provider, issuer));
    }

    [Fact]
    public async Task OnlyAFreshAnswerToTheProviderTakesThePlaceOfThePassword()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);
        const string Refused = $"{PersonalData}?error={Reauthenticate}";

        // The session is new, but nobody says when the person was asked.
        Assert.Equal((HttpStatusCode.Forbidden, Reauthenticate), await AskAsync(browser, "Deletion"));
        Assert.Equal(Refused, await ConfirmAsync(browser, issuer));

        // The provider still knows the person and opens another session without a question.
        issuer.AuthenticatedAt = api.Clock.GetUtcNow().AddMinutes(-11);
        Assert.Equal("/", await SignInAsync(browser, provider, issuer));
        Assert.Equal((HttpStatusCode.Forbidden, Reauthenticate), await AskAsync(browser, "Deletion"));
        Assert.Equal(Refused, await ConfirmAsync(browser, issuer));
        issuer.AuthenticatedAt = api.Clock.GetUtcNow().AddHours(1);
        Assert.Equal(Refused, await ConfirmAsync(browser, issuer));
        Assert.Equal((HttpStatusCode.Forbidden, Reauthenticate), await AskAsync(browser, "Deletion"));

        issuer.AuthenticatedAt = api.Clock.GetUtcNow();
        Assert.Equal(PersonalData, await ConfirmAsync(browser, issuer));
        Assert.Equal((HttpStatusCode.Created, null), await AskAsync(browser, "Deletion"));
        api.Clock.Advance(TimeSpan.FromMinutes(12));
        Assert.Equal((HttpStatusCode.Forbidden, Reauthenticate), await AskAsync(browser, "Correction"));
        using var leave = await browser.PostAsync("/api/v1/profile/leave", new { });

        Assert.Equal(HttpStatusCode.Forbidden, leave.StatusCode);
        Assert.Equal("ProviderSignIn", await organization.ExecuteAsync(
            "SELECT confirmation FROM identity.personal_data_requests WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task OnlyThePersonAndTheSessionThatAskedCanConfirm()
    {
        const string Failed = $"{PersonalData}?error=auth.federation_failed";
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        using var browser = await LinkAsync(api, admin, organization, issuer, $"pat@{organization.Slug}.test");
        var provider = await FindProviderAsync(admin);

        var started = issuer.AuthorizeAgain(await StartConfirmationAsync(browser));
        Assert.Equal("/", await SignInAsync(browser, provider, issuer));
        issuer.AuthenticatedAt = api.Clock.GetUtcNow();
        Assert.Equal(Failed, await FollowAsync(browser, started));

        var again = await StartConfirmationAsync(browser);
        issuer.SignIn(new OidcPerson("eve", $"eve@{organization.Slug}.test"));
        Assert.Equal(Failed, await FollowAsync(browser, issuer.AuthorizeAgain(again)));
        Assert.Equal((HttpStatusCode.Forbidden, Reauthenticate), await AskAsync(browser, "Deletion"));

        // A local session has a password to ask for, and no provider to send the person to.
        using var local = await admin.Browser.PostAsync($"{Profile}/reauthenticate");
        Assert.Equal(HttpStatusCode.NotFound, local.StatusCode);
    }

    [Fact]
    public async Task AProviderCannotCloseAnAccountThatOthersNeed()
    {
        await using var api = CreateApi();
        var (alone, aloneBrowser) = await OpenConfirmedAsync(api, issuer, isElsewhere: false);
        var (shared, sharedBrowser) = await OpenConfirmedAsync(api, other, isElsewhere: true);
        using var first = aloneBrowser;
        using var second = sharedBrowser;

        // Both accounts have a password. The answer is the same with and without another membership.
        var refusal = await CloseAsync(first, new { });
        Assert.Equal((HttpStatusCode.BadRequest, "auth.verification_failed"), (refusal.Status, refusal.Code));
        Assert.Equal(refusal, await CloseAsync(second, new { }));

        var hash = await ChangePasswordHashAsync(shared, DBNull.Value);
        await ChangePasswordHashAsync(alone, DBNull.Value);
        var elsewhere = await CloseAsync(second, new { });
        await alone.ExecuteAsync(
            "UPDATE identity.sessions SET authenticated_at = NULL WHERE tenant_id = $1", alone.Id);
        var stale = await CloseAsync(first, new { });
        Assert.Equal((HttpStatusCode.Forbidden, Reauthenticate), (elsewhere.Status, elsewhere.Code));
        Assert.Equal(stale, elsewhere);
        Assert.Equal(0L, await alone.ExecuteAsync(
            "SELECT count(*) FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
            + "WHERE m.tenant_id IN ($1, $2) AND (u.closed_at IS NOT NULL OR NOT m.is_active)", alone.Id, shared.Id));

        Assert.Equal(PersonalData, await ConfirmAsync(first, issuer));
        Assert.Equal(HttpStatusCode.NoContent, (await CloseAsync(first, new { })).Status);
        await ChangePasswordHashAsync(shared, hash!);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await CloseAsync(second, Proof)).Status);
    }

    public void Dispose()
    {
        issuer.Dispose();
        other.Dispose();
        Directory.Delete(keys, recursive: true);
    }

    private static async Task RunAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection) { Parameters = { new() { Value = id } } };
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<Uri> ChallengeAsync(BrowserClient browser, Guid provider, string returnUrl = "/") =>
        new(await FollowAsync(
            browser, $"/api/v1/auth/oidc/{provider}/challenge?returnUrl={Uri.EscapeDataString(returnUrl)}"));

    private static async Task<string> SignInAsync(
        BrowserClient browser, Guid provider, OidcIssuer issuer, string returnUrl = "/") =>
        await FollowAsync(browser, issuer.Authorize(await ChallengeAsync(browser, provider, returnUrl)));

    private static async Task<string> ReadPermissionsAsync(BrowserClient browser) =>
        (await browser.GetJsonAsync(Me)).GetProperty("permissions").GetRawText();

    private static Task<Uri> StartLinkAsync(BrowserClient browser, Guid provider) =>
        StartAsync(browser, $"{OwnIdentities}/{provider}", Proof);

    private static Task<Uri> StartConfirmationAsync(BrowserClient browser) =>
        StartAsync(browser, $"{Profile}/reauthenticate", body: null);

    private static async Task<string> ConfirmAsync(BrowserClient browser, OidcIssuer issuer) =>
        await FollowAsync(browser, issuer.AuthorizeAgain(await StartConfirmationAsync(browser)));

    private static async Task<(HttpStatusCode Status, string? Code)> AskAsync(BrowserClient browser, string kind)
    {
        using var response = await browser.PostAsync(
            $"{Profile}/data-requests", new { kind, details = "The name is wrong." });
        return (response.StatusCode, response.IsSuccessStatusCode ? null : await BrowserClient.ReadCodeAsync(response));
    }

    /// <summary>Reads everything of a refusal that a person can see.</summary>
    private static async Task<(HttpStatusCode Status, string? Code, string? Title, string? Detail)> CloseAsync(
        BrowserClient browser, object confirmation)
    {
        using var response = await browser.PostAsync($"{Profile}/close", confirmation);
        if (response.IsSuccessStatusCode)
        {
            return (response.StatusCode, null, null, null);
        }

        using var body = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (response.StatusCode, Read("code"), Read("title"), Read("detail"));

        string? Read(string name) => body.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
    }

    /// <summary>Changes the password of the only member besides the administrator.</summary>
    /// <returns>The value from before.</returns>
    private static async Task<object?> ChangePasswordHashAsync(TestOrganization organization, object hash)
    {
        const string Who = "(SELECT user_id FROM identity.external_identities WHERE tenant_id = $1)";
        var before = await organization.ExecuteAsync(
            $"SELECT password_hash FROM identity.users WHERE id = {Who}", organization.Id);
        await organization.ExecuteAsync(
            $"UPDATE identity.users SET password_hash = $2::text WHERE id = {Who}", organization.Id, hash);
        return before;
    }

    /// <summary>A member who has just answered the provider, with an ended membership elsewhere or without one.</summary>
    private async Task<(TestOrganization Organization, BrowserClient Browser)> OpenConfirmedAsync(
        ApiHost api, OidcIssuer at, bool isElsewhere)
    {
        var organization = await TestOrganization.CreateAsync(database);
        var email = $"pat@{organization.Slug}.test";
        if (isElsewhere)
        {
            var elsewhere = await TestOrganization.CreateAsync(database);
            await elsewhere.AddMemberAsync(email, Role.Requester);
            await elsewhere.DeactivateMemberAsync(email);
        }

        var browser = await LinkAsync(
            api, await ProviderAdmin.SignInAsync(api, organization), organization, at, email);
        at.AuthenticatedAt = api.Clock.GetUtcNow();
        Assert.Equal(PersonalData, await ConfirmAsync(browser, at));
        return (organization, browser);
    }

    private static async Task<Uri> StartAsync(BrowserClient browser, string path, object? body)
    {
        using var started = await browser.PostAsync(path, body);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        using var answer = JsonDocument.Parse(
            await started.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return new Uri(answer.RootElement.GetProperty("redirectUrl").GetString()!);
    }

    private static async Task<string> FollowAsync(BrowserClient browser, string path)
    {
        using var response = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.OriginalString;
    }

    private static async Task<HttpStatusCode> StatusAsync(BrowserClient browser)
    {
        using var response = await browser.GetAsync(Me);
        return response.StatusCode;
    }

    private static async Task<string?> ReadEmailAsync(BrowserClient browser) =>
        (await browser.GetJsonAsync(Me)).GetProperty("user").GetProperty("email").GetString();

    private static async Task<Guid> FindProviderAsync(ProviderAdmin admin) =>
        (await admin.Browser.GetJsonAsync(admin.Path)).EnumerateArray().First().GetProperty("id").GetGuid();

    /// <summary>The issuer calls the API itself, without a browser, cookies or an antiforgery token.</summary>
    private static async Task<HttpStatusCode> LogOutAsync(ApiHost api, Guid provider, string token)
    {
        using var http = new HttpClient(api.Server.CreateHandler()) { BaseAddress = new Uri("https://localhost") };
        using var form = new FormUrlEncodedContent([new("logout_token", token)]);
        using var response = await http.PostAsync(
            new Uri($"/api/v1/auth/oidc/{provider}/backchannel-logout", UriKind.Relative), form,
            TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    /// <summary>Adds a provider and a member with subject "pat", and signs the member in.</summary>
    private static async Task<BrowserClient> LinkAsync(
        ApiHost api, ProviderAdmin admin, TestOrganization organization, OidcIssuer issuer, string email,
        int? sessionMinutes = null)
    {
        var provider = await admin.AddAsync(ProviderAdmin.Describe(issuer, sessionMinutes: sessionMinutes));
        await organization.AddMemberAsync(email, Role.Technician);
        issuer.SignIn(new OidcPerson("pat", email));
        var browser = api.CreateBrowser();
        Assert.Equal(NotLinked, await SignInAsync(browser, provider, issuer));
        await admin.ApproveAsync(email);
        Assert.Equal("/", await SignInAsync(browser, provider, issuer));
        return browser;
    }

    private ApiHost CreateApi() => new(database, keys) { Issuers = [issuer, other] };
}
