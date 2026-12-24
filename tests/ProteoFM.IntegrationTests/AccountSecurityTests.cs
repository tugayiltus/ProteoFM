using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class AccountSecurityTests(DatabaseFixture database) : IDisposable
{
    private const string Security = "/api/v1/profile/security";
    private const string Enable = "/api/v1/profile/mfa/enable";
    private const string NewPassword = "another-long-pass-phrase";
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignInNeedsAFreshCodeOnceMfaIsOn()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var key = await SetUpAsync(browser);
        var first = AuthenticatorApp.ReadCode(key);
        using var enabled = await browser.PostAsync(Enable, new { code = first });
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        using var visitor = api.CreateBrowser();

        await AssertRejectedAsync(visitor, organization, new { }, "auth.mfa_required");
        await AssertRejectedAsync(visitor, organization, new { code = "000000" }, "auth.mfa_invalid");
        // The code that switched MFA on is used up.
        await AssertRejectedAsync(visitor, organization, new { code = first }, "auth.mfa_invalid");
        var next = AuthenticatorApp.ReadCode(key, 1);
        using var accepted = await SignInAsync(visitor, organization, new { code = next });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        await AssertRejectedAsync(visitor, organization, new { code = next }, "auth.mfa_invalid");
    }

    [Fact]
    public async Task StolenSessionCannotGuessTheCodeOfAnUnfinishedSetup()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var key = await SetUpAsync(browser);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await browser.PostAsync(Enable, new { code = "000000" });
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var right = await browser.PostAsync(Enable, new { code = AuthenticatorApp.ReadCode(key) });

        Assert.Equal(HttpStatusCode.BadRequest, right.StatusCode);
        Assert.False((await browser.GetJsonAsync(Security)).GetProperty("mfaEnabled").GetBoolean());
    }

    [Fact]
    public async Task RecoveryCodeWorksOnce()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var (_, codes) = await EnableAsync(browser);
        Assert.Equal(10, codes.Count);
        using var visitor = api.CreateBrowser();

        using var accepted = await SignInAsync(visitor, organization, new { recoveryCode = codes[0] });

        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        await AssertRejectedAsync(visitor, organization, new { recoveryCode = codes[0] }, "auth.mfa_invalid");
        var state = await browser.GetJsonAsync(Security);
        Assert.True(state.GetProperty("mfaEnabled").GetBoolean());
        Assert.Equal(9, state.GetProperty("recoveryCodesLeft").GetInt32());
    }

    [Fact]
    public async Task BlankRecoveryCodeNeverWorks()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var (_, codes) = await EnableAsync(browser);
        var password = TestOrganization.Password;

        // An empty list of codes is stored as an empty text, which must not match an empty answer.
        foreach (var recoveryCode in codes)
        {
            var next = password == NewPassword ? TestOrganization.Password : NewPassword;
            using var used = await browser.PutAsync(
                "/api/v1/profile/password", new { currentPassword = password, newPassword = next, recoveryCode });
            Assert.Equal(HttpStatusCode.NoContent, used.StatusCode);
            password = next;
        }

        Assert.Equal(TestOrganization.Password, password);
        using var visitor = api.CreateBrowser();
        await AssertRejectedAsync(visitor, organization, new { recoveryCode = "" }, "auth.mfa_invalid");
        await AssertRejectedAsync(visitor, organization, new { recoveryCode = " " }, "auth.mfa_invalid");
    }

    [Fact]
    public async Task DatabaseHoldsNoReadableSecret()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var (key, codes) = await EnableAsync(browser);

        var stored = (string)(await organization.ExecuteAsync(
            "SELECT string_agg(value, ' ') FROM identity.user_tokens WHERE user_id = "
            + "(SELECT id FROM identity.users WHERE email = $1)", organization.AdminEmail))!;

        Assert.DoesNotContain(key, stored, StringComparison.Ordinal);
        Assert.All(codes, code => Assert.DoesNotContain(code, stored, StringComparison.Ordinal));
    }

    [Fact]
    public async Task WrongCodesLockTheAccount()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var (key, _) = await EnableAsync(browser);
        using var visitor = api.CreateBrowser();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await AssertRejectedAsync(visitor, organization, new { code = "000000" }, "auth.mfa_invalid");
        }

        await AssertRejectedAsync(
            visitor, organization, new { code = AuthenticatorApp.ReadCode(key, 1) }, "auth.invalid_credentials");
    }

    [Fact]
    public async Task TurningMfaOffNeedsThePasswordAndACode()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var (key, codes) = await EnableAsync(browser);
        const string Disable = "/api/v1/profile/mfa/disable";

        using var noPassword = await browser.PostAsync(Disable, new { password = "wrong", code = AuthenticatorApp.ReadCode(key, 1) });
        using var noCode = await browser.PostAsync(Disable, new { password = TestOrganization.Password });
        Assert.Equal(HttpStatusCode.BadRequest, noPassword.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noCode.StatusCode);
        using var restart = await browser.PostAsync(
            "/api/v1/profile/mfa/setup",
            new { password = TestOrganization.Password, code = AuthenticatorApp.ReadCode(key, 1) });
        Assert.Equal(HttpStatusCode.Conflict, restart.StatusCode);

        using var done = await browser.PostAsync(
            Disable, new { password = TestOrganization.Password, recoveryCode = codes[0] });

        Assert.Equal(HttpStatusCode.NoContent, done.StatusCode);
        Assert.False((await browser.GetJsonAsync(Security)).GetProperty("mfaEnabled").GetBoolean());
        using var visitor = await SignInAsync(api, organization);
    }

    [Fact]
    public async Task NewRecoveryCodesReplaceTheOldOnes()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        var (key, old) = await EnableAsync(browser);

        using var response = await browser.PostAsync(
            "/api/v1/profile/mfa/recovery-codes",
            new { password = TestOrganization.Password, code = AuthenticatorApp.ReadCode(key, 1) });

        var codes = await ReadCodesAsync(response);
        Assert.Equal(10, codes.Count);
        using var visitor = api.CreateBrowser();
        await AssertRejectedAsync(visitor, organization, new { recoveryCode = old[0] }, "auth.mfa_invalid");
        using var accepted = await SignInAsync(visitor, organization, new { recoveryCode = codes[0] });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    [Fact]
    public async Task PasswordChangeKeepsThisSessionAndEndsTheOthers()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        using var other = await SignInAsync(api, organization);

        using var weak = await ChangePasswordAsync(browser, TestOrganization.Password, "short");
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var errors = (await weak.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("errors");
        Assert.Contains("too_short", errors.GetProperty("newPassword").EnumerateArray().Select(item => item.GetString()));
        using var changed = await ChangePasswordAsync(browser, TestOrganization.Password, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        using var mine = await browser.GetAsync("/api/v1/me");
        using var theirs = await other.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, theirs.StatusCode);
    }

    [Fact]
    public async Task StolenSessionCannotGuessThePassword()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await SignInAsync(api, organization);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await ChangePasswordAsync(browser, $"guess-{attempt}", NewPassword);
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        using var right = await ChangePasswordAsync(browser, TestOrganization.Password, NewPassword);

        Assert.Equal(HttpStatusCode.BadRequest, right.StatusCode);
        Assert.Equal("auth.verification_failed", await BrowserClient.ReadCodeAsync(right));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static Task<HttpResponseMessage> ChangePasswordAsync(
        BrowserClient browser, string currentPassword, string newPassword) =>
        browser.PutAsync("/api/v1/profile/password", new { currentPassword, newPassword });

    private static async Task<(string Key, IReadOnlyList<string> Codes)> EnableAsync(BrowserClient browser)
    {
        var key = await SetUpAsync(browser);
        using var enabled = await browser.PostAsync(Enable, new { code = AuthenticatorApp.ReadCode(key) });
        return (key, await ReadCodesAsync(enabled));
    }

    private static async Task<string> SetUpAsync(BrowserClient browser)
    {
        using var setup = await browser.PostAsync(
            "/api/v1/profile/mfa/setup", new { password = TestOrganization.Password });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var body = await setup.Content.ReadFromJsonAsync<JsonElement>(Token);
        var key = body.GetProperty("key").GetString()!;
        Assert.StartsWith("otpauth://totp/", body.GetProperty("uri").GetString(), StringComparison.Ordinal);
        return key;
    }

    private static async Task<IReadOnlyList<string>> ReadCodesAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        return [.. body.GetProperty("recoveryCodes").EnumerateArray().Select(code => code.GetString()!)];
    }

    private static async Task<BrowserClient> SignInAsync(ApiHost api, TestOrganization organization)
    {
        var browser = api.CreateBrowser();
        using var response = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return browser;
    }

    private static Task<HttpResponseMessage> SignInAsync(
        BrowserClient browser, TestOrganization organization, object secondFactor)
    {
        var body = JsonSerializer.SerializeToNode(secondFactor)!.AsObject();
        body["organization"] = organization.Slug;
        body["email"] = organization.AdminEmail;
        body["password"] = TestOrganization.Password;
        return browser.PostAsync("/api/v1/auth/local/sign-in", body);
    }

    private static async Task AssertRejectedAsync(
        BrowserClient browser, TestOrganization organization, object secondFactor, string code)
    {
        using var response = await SignInAsync(browser, organization, secondFactor);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(code, await BrowserClient.ReadCodeAsync(response));
    }
}
