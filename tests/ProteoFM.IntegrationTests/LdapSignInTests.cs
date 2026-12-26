using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

[Trait("Category", DirectoryFixture.Category)]
public sealed class LdapSignInTests(DatabaseFixture database, DirectoryFixture directories)
    : IClassFixture<DirectoryFixture>, IDisposable
{
    private const string NotLinked = "auth.identity_not_linked";
    private const string Rejected = "auth.invalid_credentials";
    private const string Unavailable = "auth.provider_unavailable";
    private static readonly TimeSpan LockObservation = TimeSpan.FromSeconds(2);
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private readonly OidcIssuer issuer = new("first");
    private readonly OidcIssuer other = new("second");

    [Fact]
    public async Task TwoDirectoriesAndTwoIssuersWorkInOneOrganizationAtOnce()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        await admin.AddAsync(ProviderAdmin.Describe(issuer));
        await admin.AddAsync(ProviderAdmin.Describe(other));
        var first = await admin.AddAsync(directories.First.Describe());
        var second = await admin.AddAsync(directories.Second.Describe());

        // Both directories know a "pat". They are different people here.
        var (left, right) = ($"left@{organization.Slug}.test", $"right@{organization.Slug}.test");
        await LinkAsync(api, admin, organization, first, left);
        await LinkAsync(api, admin, organization, second, right);

        var emails = await Task.WhenAll(ReadEmailAsync(api, first), ReadEmailAsync(api, second));
        Assert.Equal([left, right], emails);
        Assert.Equal(4, (await admin.Browser.GetJsonAsync(admin.Path)).EnumerateArray()
            .Count(row => row.GetProperty("isEnabled").GetBoolean()));
    }

    [Theory]
    [InlineData("pat", "wrong")]
    [InlineData("pat", "")]
    [InlineData("pat", " ")]
    [InlineData("nobody", DirectoryServer.PersonPassword)]
    [InlineData("", DirectoryServer.PersonPassword)]
    [InlineData("*", DirectoryServer.PersonPassword)]
    [InlineData("pat)(uid=*", DirectoryServer.PersonPassword)]
    [InlineData("pat", "\0")]
    [InlineData("pat", "\0" + DirectoryServer.PersonPassword)]
    [InlineData("pat", DirectoryServer.PersonPassword + "\0x")]
    [InlineData("pat\0x", DirectoryServer.PersonPassword)]
    public async Task WrongCredentialsAllGetTheSameAnswer(string login, string password)
    {
        await using var api = CreateApi();
        var (_, _, provider) = await CreateAsync(api);

        Assert.Equal((HttpStatusCode.Unauthorized, Rejected), await SignInAsync(api, provider, login, password));
    }

    [Fact]
    public async Task LoginThatMatchesTwoPeopleIsRefused()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(directories.First.Describe(loginAttribute: "mail"));

        Assert.Equal(
            (HttpStatusCode.Unauthorized, Rejected),
            await SignInAsync(api, provider, DirectoryServer.SharedMail, DirectoryServer.PersonPassword));
        Assert.Equal(
            (HttpStatusCode.Forbidden, NotLinked),
            await SignInAsync(api, provider, "pat@first.test", DirectoryServer.PersonPassword));
    }

    [Fact]
    public async Task PasswordOfAnotherDirectoryIsNeverTried()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(directories.First.Describe());

        // The local account has this password. The directory does not know the person.
        Assert.Equal(
            (HttpStatusCode.Unauthorized, Rejected),
            await SignInAsync(api, provider, organization.AdminEmail, TestOrganization.Password));
    }

    [Fact]
    public async Task StartTlsProtectsAPlainPort()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(
            directories.First.Describe([directories.First.PlainAddress], security: "StartTls"));
        var stranger = await admin.CreateAsync(
            directories.Untrusted.Describe([directories.Untrusted.PlainAddress], security: "StartTls"));
        Assert.Equal("tls_failed", await TestCodeAsync(admin, stranger));

        Assert.Equal(
            (HttpStatusCode.Forbidden, NotLinked),
            await SignInAsync(api, provider, "pat", DirectoryServer.PersonPassword));
    }

    [Fact]
    public async Task StartTlsWaitsForAServerThatIsStillBusy()
    {
        using var busy = new BusyDirectory();
        await using var api = CreateApi(busy.Address);
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);

        var provider = await admin.CreateAsync(directories.First.Describe([busy.Address], security: "StartTls"));

        // The second request is accepted, and this server then fails to encrypt.
        Assert.Equal("tls_failed", await TestCodeAsync(admin, provider));
    }

    [Fact]
    public async Task ServerWithoutATrustedCertificateNeverPassesTheTest()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);

        var stranger = await admin.CreateAsync(directories.Untrusted.Describe());
        Assert.Equal("tls_failed", await TestCodeAsync(admin, stranger));
        using var enabled = await admin.EnableAsync(stranger);
        Assert.Equal(HttpStatusCode.Conflict, enabled.StatusCode);

        var address = directories.First.MisnamedAddress;
        Assert.Equal("tls_failed", await TestCodeAsync(
            admin, await admin.CreateAsync(directories.First.Describe([address]))));
    }

    [Fact]
    public async Task TestNamesTheProblemAndShowsTheMapping()
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var first = directories.First;

        Assert.Equal("client_rejected", await TestCodeAsync(
            admin, await admin.CreateAsync(first.Describe(secret: "wrong"))));
        Assert.Equal("client_rejected", await TestCodeAsync(
            admin, await admin.CreateAsync(first.Describe(bindDn: "not a name"))));
        Assert.Equal("unreachable", await TestCodeAsync(
            admin, await admin.CreateAsync(first.Describe([DirectoryServer.ClosedAddress]))));
        Assert.Equal("base_not_found", await TestCodeAsync(
            admin, await admin.CreateAsync(first.Describe(baseDn: $"ou=missing,{first.BaseDn}"))));

        var provider = await admin.CreateAsync(first.Describe());
        var result = await admin.TestAsync(provider, new { sampleLogin = "pat" });
        Assert.True(result.GetProperty("passed").GetBoolean());
        var sample = result.GetProperty("sample");
        Assert.Equal("pat@first.test", sample.GetProperty("email").GetString());
        Assert.Equal("pat of first", sample.GetProperty("displayName").GetString());
        Assert.True(Guid.TryParse(sample.GetProperty("subjectId").GetString(), out _));
        Assert.Equal(JsonValueKind.Null, (await admin.TestAsync(provider, new { sampleLogin = "nobody" }))
            .GetProperty("sample").ValueKind);
    }

    [Fact]
    public async Task SameDirectoryCannotBeAddedTwice()
    {
        await using var api = CreateApi();
        var (_, admin, _) = await CreateAsync(api);

        // The second entry names the server differently, but the directory is the same.
        var again = await admin.CreateAsync(
            directories.First.Describe([directories.First.PlainAddress], security: "StartTls"));

        using var response = await admin.Browser.PostAsync($"{admin.Path}/{again}/test", new { });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("provider.duplicate", await BrowserClient.ReadCodeAsync(response));
    }

    [Theory]
    [InlineData("localhost:1", "dc=first,dc=test", "uid", "servers")]
    [InlineData("localhost", "dc=first,dc=test", "uid", "servers")]
    [InlineData(DirectoryServer.ClosedAddress, "", "uid", "baseDn")]
    [InlineData(DirectoryServer.ClosedAddress, "dc=first,dc=test", "uid=*)(x", "loginAttribute")]
    public async Task InvalidSettingsAreRefused(
        string server, string baseDn, string loginAttribute, string field)
    {
        await using var api = CreateApi();
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);

        using var response = await admin.Browser.PostAsync(
            admin.Path, directories.First.Describe([server], baseDn: baseDn, loginAttribute: loginAttribute));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("validation.failed", problem.GetProperty("code").GetString());
        Assert.Equal(
            [$"settings.ldap.{field}"], problem.GetProperty("errors").EnumerateObject().Select(item => item.Name));
    }

    [Fact]
    public async Task NextServerTakesOverAndAnOfflineDirectoryLeavesLocalSignInAlone()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var own = directories.CreateServer("temporary");
        await own.StartAsync();
        await using var api = CreateApi(own.SecureAddress);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.AddAsync(own.Describe([DirectoryServer.ClosedAddress, own.SecureAddress]));
        Assert.Equal(
            (HttpStatusCode.Forbidden, NotLinked),
            await SignInAsync(api, provider, "pat", DirectoryServer.PersonPassword));

        await own.StopAsync();

        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, Unavailable),
            await SignInAsync(api, provider, "pat", DirectoryServer.PersonPassword));
        using var browser = api.CreateBrowser();
        using var local = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, local.StatusCode);
    }

    [Fact]
    public async Task DisabledOrUnknownProviderRefusesEverybody()
    {
        await using var api = CreateApi();
        var (_, admin, provider) = await CreateAsync(api);
        using var disabled = await admin.Browser.PostAsync($"{admin.Path}/{provider}/disable");

        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, Unavailable),
            await SignInAsync(api, provider, "pat", DirectoryServer.PersonPassword));
        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, Unavailable),
            await SignInAsync(api, Guid.NewGuid(), "pat", DirectoryServer.PersonPassword));
    }

    [Fact]
    public async Task OneLoginCannotBeGuessedWithoutLimit()
    {
        await using var api = CreateApi();
        var (_, _, provider) = await CreateAsync(api);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await SignInAsync(api, provider, attempt % 2 == 0 ? "pat" : " PAT ", "wrong");
        }

        Assert.Equal(
            (HttpStatusCode.TooManyRequests, "rate_limited"),
            await SignInAsync(api, provider, "pat", DirectoryServer.PersonPassword));
        Assert.Equal(
            (HttpStatusCode.Forbidden, NotLinked),
            await SignInAsync(api, provider, "sam", DirectoryServer.PersonPassword));
    }

    /// <summary>A directory ignores more differences than letter case, such as wide forms of the same letters.</summary>
    [Fact]
    public async Task OtherSpellingsOfALoginShareItsLimit()
    {
        await using var api = CreateApi();
        var (_, _, provider) = await CreateAsync(api);
        Assert.Equal(
            (HttpStatusCode.Forbidden, NotLinked),
            await SignInAsync(api, provider, "\uFF50at", DirectoryServer.PersonPassword));
        foreach (var login in (string[])["\uFF50at", "p\uFF41t", "pa\uFF54", "\uFF50\uFF41t"])
        {
            await SignInAsync(api, provider, login, "wrong");
        }

        Assert.Equal(
            (HttpStatusCode.Unauthorized, "auth.invalid_credentials"),
            await SignInAsync(api, provider, "pat", DirectoryServer.PersonPassword));
    }

    [Theory]
    [InlineData("server")]
    [InlineData("security")]
    [InlineData("account")]
    public async Task NewTargetNeedsTheSecretAgain(string change)
    {
        await using var api = CreateApi();
        var (_, admin, provider) = await CreateAsync(api);
        var first = directories.First;
        var changed = change switch
        {
            "server" => first.Describe([directories.Second.SecureAddress]),
            "security" => first.Describe(security: "StartTls"),
            _ => first.Describe(bindDn: $"cn=other,{first.BaseDn}"),
        };
        var body = JsonSerializer.SerializeToNode(changed)!.AsObject();
        body.Remove("kind");
        body["secret"] = null;
        body["revision"] = (await admin.ReadAsync(provider)).GetProperty("revision").GetInt32();

        using var response = await admin.Browser.PutAsync($"{admin.Path}/{provider}", body);

        Assert.True(response.IsSuccessStatusCode);
        Assert.False((await admin.ReadAsync(provider)).GetProperty("hasSecret").GetBoolean());
        Assert.Equal("secret_missing", await TestCodeAsync(admin, provider));
    }

    [Fact]
    public async Task MemberCannotLinkADirectoryOfAnotherOrganization()
    {
        await using var api = CreateApi();
        var (_, _, foreign) = await CreateAsync(api);
        var (_, admin, _) = await CreateAsync(api);

        using var response = await admin.Browser.PostAsync($"/api/v1/profile/identities/{foreign}/ldap", new
        {
            password = TestOrganization.Password,
            login = "pat",
            directoryPassword = DirectoryServer.PersonPassword,
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", await BrowserClient.ReadCodeAsync(response));
    }

    [Fact]
    public async Task SignedInMemberLinksTheirDirectoryAccount()
    {
        await using var api = CreateApi();
        var (organization, admin, provider) = await CreateAsync(api);
        var link = $"/api/v1/profile/identities/{provider}/ldap";

        using var wrongLocal = await admin.Browser.PostAsync(link, new
        {
            password = "wrong",
            login = "pat",
            directoryPassword = DirectoryServer.PersonPassword,
        });
        Assert.Equal("auth.verification_failed", await BrowserClient.ReadCodeAsync(wrongLocal));
        using var wrongDirectory = await admin.Browser.PostAsync(link, new
        {
            password = TestOrganization.Password,
            login = "pat",
            directoryPassword = "wrong",
        });
        Assert.Equal(HttpStatusCode.BadRequest, wrongDirectory.StatusCode);
        using var linked = await admin.Browser.PostAsync(link, new
        {
            password = TestOrganization.Password,
            login = "pat",
            directoryPassword = DirectoryServer.PersonPassword,
        });
        Assert.Equal(HttpStatusCode.NoContent, linked.StatusCode);

        Assert.Equal(organization.AdminEmail, await ReadEmailAsync(api, provider));
    }

    [Fact]
    public async Task IdentityThatChangesItsOwnerDuringSignInStartsNoSession()
    {
        await using var api = CreateApi();
        var (organization, admin, provider) = await CreateAsync(api);
        await LinkAsync(api, admin, organization, provider, $"pat@{organization.Slug}.test");
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var move = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(
            """
            WITH protected AS (
                UPDATE identity.users SET two_factor_enabled = true WHERE email = $1 RETURNING id)
            UPDATE identity.external_identities SET user_id = (SELECT id FROM protected) WHERE tenant_id = $2
            """,
            connection)
        {
            Parameters = { new() { Value = organization.AdminEmail }, new() { Value = organization.Id } },
        };
        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        using var browser = api.CreateBrowser();

        var signIn = browser.PostAsync(Endpoint(provider), Login("pat", DirectoryServer.PersonPassword));
        await Task.WhenAny(signIn, Task.Delay(LockObservation, TestContext.Current.CancellationToken));
        Assert.False(signIn.IsCompleted);
        await move.CommitAsync(TestContext.Current.CancellationToken);

        using var response = await signIn;
        Assert.NotEqual(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("auth.federation_failed", await BrowserClient.ReadCodeAsync(response));
    }

    [Fact]
    public async Task DirectoryPasswordDoesNotReplaceTheSecondFactor()
    {
        await using var api = CreateApi();
        var (organization, admin, provider) = await CreateAsync(api);
        using var linked = await admin.Browser.PostAsync($"/api/v1/profile/identities/{provider}/ldap", new
        {
            password = TestOrganization.Password,
            login = "pat",
            directoryPassword = DirectoryServer.PersonPassword,
        });
        Assert.Equal(HttpStatusCode.NoContent, linked.StatusCode);
        using var setup = await admin.Browser.PostAsync(
            "/api/v1/profile/mfa/setup", new { password = TestOrganization.Password });
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("key").GetString()!;
        using var enabled = await admin.Browser.PostAsync(
            "/api/v1/profile/mfa/enable", new { code = AuthenticatorApp.ReadCode(key) });
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);

        Assert.Equal((HttpStatusCode.Unauthorized, "auth.mfa_required"), await SignInWithCodeAsync(null));
        Assert.Equal((HttpStatusCode.Unauthorized, "auth.mfa_invalid"), await SignInWithCodeAsync("000000"));
        Assert.Equal(
            (HttpStatusCode.NoContent, null), await SignInWithCodeAsync(AuthenticatorApp.ReadCode(key, 1)));

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var browser = api.CreateBrowser();
            using var wrong = await browser.PostAsync(
                "/api/v1/auth/local/sign-in",
                new { organization = organization.Slug, email = organization.AdminEmail, password = "wrong" });
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        Assert.Equal(
            (HttpStatusCode.Unauthorized, Rejected), await SignInWithCodeAsync(AuthenticatorApp.ReadCode(key, -1)));

        async Task<(HttpStatusCode Status, string? Code)> SignInWithCodeAsync(string? code)
        {
            using var browser = api.CreateBrowser();
            using var response = await browser.PostAsync(
                Endpoint(provider), new { login = "pat", password = DirectoryServer.PersonPassword, code });
            return (response.StatusCode, response.IsSuccessStatusCode ? null : await BrowserClient.ReadCodeAsync(response));
        }
    }

    [Fact]
    public async Task DirectoryThatIsNoLongerApprovedGetsNoPassword()
    {
        Guid provider;
        await using (var before = CreateApi())
        {
            (_, _, provider) = await CreateAsync(before);
            Assert.Equal(
                (HttpStatusCode.Forbidden, NotLinked),
                await SignInAsync(before, provider, "pat", DirectoryServer.PersonPassword));
        }

        var settings = directories.Settings
            .Where(pair => !pair.Key.StartsWith("Federation:ApprovedHosts", StringComparison.Ordinal)).ToDictionary();
        await using var after = new ApiHost(database, keys) { Settings = settings };

        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, Unavailable),
            await SignInAsync(after, provider, "pat", DirectoryServer.PersonPassword));
    }

    [Fact]
    public async Task ThePasswordCheckOfADirectoryCountsForTenMinutes()
    {
        await using var api = CreateApi();
        var (organization, admin, provider) = await CreateAsync(api);
        await LinkAsync(api, admin, organization, provider, $"pat@{organization.Slug}.test");
        using var browser = api.CreateBrowser();
        using var signIn = await browser.PostAsync(
            Endpoint(provider), Login("pat", DirectoryServer.PersonPassword));

        using var fresh = await browser.PostAsync("/api/v1/profile/data-requests", new { kind = "Deletion" });
        api.Clock.Advance(TimeSpan.FromMinutes(11));
        using var old = await browser.PostAsync("/api/v1/profile/leave", new { });

        Assert.Equal(HttpStatusCode.Created, fresh.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, old.StatusCode);
        Assert.Equal("auth.reauthentication_required", await BrowserClient.ReadCodeAsync(old));
    }

    public void Dispose()
    {
        issuer.Dispose();
        other.Dispose();
        Directory.Delete(keys, recursive: true);
    }

    private static object Login(string login, string password) => new { login, password };

    private static string Endpoint(Guid provider) => $"/api/v1/auth/ldap/{provider}/sign-in";

    private static async Task<(HttpStatusCode Status, string? Code)> SignInAsync(
        ApiHost api, Guid provider, string login, string password)
    {
        using var browser = api.CreateBrowser();
        using var response = await browser.PostAsync(Endpoint(provider), Login(login, password));
        return (response.StatusCode, await BrowserClient.ReadCodeAsync(response));
    }

    private static async Task<string?> ReadEmailAsync(ApiHost api, Guid provider)
    {
        using var browser = api.CreateBrowser();
        using var response = await browser.PostAsync(
            Endpoint(provider), Login("pat", DirectoryServer.PersonPassword));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return (await browser.GetJsonAsync("/api/v1/me")).GetProperty("user").GetProperty("email").GetString();
    }

    private static async Task<string?> TestCodeAsync(ProviderAdmin admin, Guid provider)
    {
        var result = await admin.TestAsync(provider);
        Assert.False(result.GetProperty("passed").GetBoolean());
        return result.GetProperty("code").GetString();
    }

    private static async Task LinkAsync(
        ApiHost api, ProviderAdmin admin, TestOrganization organization, Guid provider, string email)
    {
        await organization.AddMemberAsync(email, Role.Technician);
        Assert.Equal(
            (HttpStatusCode.Forbidden, NotLinked),
            await SignInAsync(api, provider, "pat", DirectoryServer.PersonPassword));
        await admin.ApproveAsync(email);
    }

    private async Task<(TestOrganization Organization, ProviderAdmin Admin, Guid Provider)> CreateAsync(ApiHost api)
    {
        var organization = await TestOrganization.CreateAsync(database);
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        return (organization, admin, await admin.AddAsync(directories.First.Describe()));
    }

    private ApiHost CreateApi(string? address = null)
    {
        var settings = directories.Settings;
        if (address is not null)
        {
            settings["Federation:ApprovedHosts:20"] = address;
        }

        return new ApiHost(database, keys) { Issuers = [issuer, other], Settings = settings };
    }
}
