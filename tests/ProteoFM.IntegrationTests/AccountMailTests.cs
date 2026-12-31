using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because a worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class AccountMailTests(DatabaseFixture database, MailFixture mail) : IClassFixture<MailFixture>, IDisposable
{
    private const string NewPassword = "another-long-pass-phrase";
    private const string Forgot = "/api/v1/auth/password/forgot";
    private const string Reset = "/api/v1/auth/password/reset";
    private const string HasRecipient =
        "EXISTS (SELECT 1 FROM identity.users u WHERE position(u.id::text in payload::text) > 0)";

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MemberHearsAboutAnApprovedIdentity()
    {
        using var issuer = new OidcIssuer("mailed");
        var organization = await TestOrganization.CreateAsync(database);
        var email = $"pat@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Requester);
        await using var api = new ApiHost(database, keys) { Issuers = [issuer] };
        var admin = await ProviderAdmin.SignInAsync(api, organization);
        var provider = await admin.CreateAsync(ProviderAdmin.Describe(issuer));
        await organization.ExecuteAsync(
            "INSERT INTO identity.identity_link_requests "
            + "(id, tenant_id, provider_id, authority_key, subject_id, created_at, expires_at) "
            + "VALUES (gen_random_uuid(), $1, $2, 'oidc:x', 'pat', now(), now() + interval '1 hour')",
            organization.Id, provider);
        using var worker = await StartWorkerAsync();

        await admin.ApproveAsync(email);

        Assert.Single(await mail.WaitAsync(email, 1));
    }

    [Fact]
    public async Task MailedLinkSetsANewPasswordOnceAndEndsEverySession()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await other.AddMemberAsync(organization.AdminEmail, Role.Requester);
        await using var api = new ApiHost(database, keys);
        using var here = await SignInAsync(api, organization, organization.AdminEmail);
        using var elsewhere = await SignInAsync(api, other, organization.AdminEmail);
        using var worker = await StartWorkerAsync();
        using var browser = api.CreateBrowser();

        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);
        var link = (await mail.WaitAsync(organization.AdminEmail, 1))[0].ReadLink("/reset-password");
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND position($2 in payload::text) > 0",
            organization.Id, link["token"]));
        var request = new
        {
            organization = link["organization"],
            userId = link["user"],
            token = link["token"],
            newPassword = NewPassword,
        };
        using var reset = await browser.PostAsync(Reset, request);
        using var again = await browser.PostAsync(Reset, request);

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal("auth.token_invalid", await BrowserClient.ReadCodeAsync(again));
        using var hereNow = await here.GetAsync("/api/v1/me");
        using var elsewhereNow = await elsewhere.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, hereNow.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, elsewhereNow.StatusCode);
        using var oldPassword = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        using var newPassword = await browser.SignInAsync(organization.Slug, organization.AdminEmail, NewPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, newPassword.StatusCode);

        // The owner of the address learns about a change that somebody else may have made.
        await mail.WaitAsync(organization.AdminEmail, 2);
        await worker.StopAsync(Token);
    }

    [Fact]
    public async Task ResetDoesNotGiveNewAttemptsAtTheSecondFactor()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var worker = await StartWorkerAsync();
        using var browser = await SignInAsync(api, organization, organization.AdminEmail);
        using var setup = await browser.PostAsync(
            "/api/v1/profile/mfa/setup", new { password = TestOrganization.Password });
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("key").GetString()!;
        using var enabled = await browser.PostAsync(
            "/api/v1/profile/mfa/enable", new { code = AuthenticatorApp.ReadCode(key) });
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        await mail.WaitAsync(organization.AdminEmail, 1);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await SignInWithCodeAsync(browser, organization, TestOrganization.Password, "000000");
            Assert.Equal("auth.mfa_invalid", await BrowserClient.ReadCodeAsync(wrong));
        }

        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);
        var link = (await mail.WaitAsync(organization.AdminEmail, 2))[0].ReadLink("/reset-password");
        using var reset = await browser.PostAsync(
            Reset, new { organization = organization.Slug, userId = link["user"], token = link["token"], newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        using var locked = await SignInWithCodeAsync(
            browser, organization, NewPassword, AuthenticatorApp.ReadCode(key, 1));
        Assert.Equal("auth.invalid_credentials", await BrowserClient.ReadCodeAsync(locked));
        await worker.StopAsync(Token);
    }

    [Fact]
    public async Task AForgedServerNameDoesNotReachTheMailedLink()
    {
        const string Attacker = "attacker.example";
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var worker = await StartWorkerAsync();
        using var browser = api.CreateBrowser();
        browser.ClaimedHost = Attacker;

        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);

        // ReadLink looks for the address in the settings.
        var message = (await mail.WaitAsync(organization.AdminEmail, 1))[0];
        Assert.NotEmpty(message.ReadLink("/reset-password")["token"]);
        Assert.DoesNotContain(Attacker, message.Text, StringComparison.OrdinalIgnoreCase);
        await worker.StopAsync(Token);
    }

    [Fact]
    public async Task ARefusedMessageLeavesNoAddressInTheLog()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        await using var refusing = new FakeMailServer(offersEncryption: false);
        using var logs = new LogRecorder();
        using var worker = await StartWorkerAsync(new("Mail:Host", "127.0.0.1"), new("Mail:Port", $"{refusing.Port}"));
        logs.Listen(worker.Services);
        using var browser = api.CreateBrowser();

        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!1L.Equals(await CountEventsAsync(organization, "last_error IS NOT NULL")) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, Token);
        }

        await worker.StopAsync(Token);
        Assert.Contains("RCPT", refusing.Commands);
        Assert.Contains(logs.Lines, line => line.Contains("SmtpCommandException", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Lines, line => line.Contains(organization.AdminEmail, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AResetLinkNeedsTheSharedKeysAndAnInvitationDoesNot()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var admin = await SignInAsync(api, organization, organization.AdminEmail);
        using var worker = await StartWorkerAsync();
        using var browser = api.CreateBrowser();
        var guest = $"guest@{organization.Slug}.test";
        using var invited = await admin.PostAsync($"/api/v1/orgs/{organization.Id}/invitations", new
        {
            email = guest,
            grants = new[] { new { role = nameof(Role.Planner), facilityId = organization.FacilityId } },
        });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);
        var link = (await mail.WaitAsync(organization.AdminEmail, 1))[0].ReadLink("/reset-password");
        var code = (await mail.WaitAsync(guest, 1))[0].ReadLink("/invitations/accept")["code"];
        await database.WaitForCodeAsync("identity.invitations", code);

        // The same installation after its keys were replaced, for example because one was seen by a stranger.
        var otherKeys = Directory.CreateDirectory(Path.Combine(keys, "replaced")).FullName;
        await using var later = new ApiHost(database, otherKeys);
        const string Chosen = NewPassword;
        using var laterBrowser = later.CreateBrowser();
        using var reset = await laterBrowser.PostAsync(
            Reset, new { organization = organization.Slug, userId = link["user"], token = link["token"], newPassword = Chosen });
        using var accepted = await laterBrowser.PostAsync(
            "/api/v1/invitations/accept", new { code, displayName = "Guest", password = Chosen });

        Assert.Equal("auth.token_invalid", await BrowserClient.ReadCodeAsync(reset));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await worker.StopAsync(Token);
    }

    [Fact]
    public async Task LinkOfOnePersonDoesNotResetAnother()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var member = $"member@{organization.Slug}.test";
        await organization.AddMemberAsync(member, Role.Requester);
        await using var api = new ApiHost(database, keys);
        using var worker = await StartWorkerAsync();
        using var browser = api.CreateBrowser();
        await RequestAsync(browser, Forgot, organization, member);
        var link = (await mail.WaitAsync(member, 1))[0].ReadLink("/reset-password");
        var admin = await organization.ExecuteAsync(
            "SELECT id FROM identity.users WHERE email = $1", organization.AdminEmail);

        using var response = await browser.PostAsync(
            Reset, new { organization = organization.Slug, userId = admin, token = link["token"], newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("auth.token_invalid", await BrowserClient.ReadCodeAsync(response));
        await worker.StopAsync(Token);
    }

    [Fact]
    public async Task UnknownAddressLooksTheSameAndGetsNoMail()
    {
        var organization = await TestOrganization.CreateAsync(database);
        var stranger = $"stranger@{organization.Slug}.test";
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();

        await RequestAsync(browser, Forgot, organization, stranger);

        // The same work happens as for a member, so timing does not reveal which accounts exist.
        Assert.Equal(1L, await CountEventsAsync(organization, "processed_at IS NULL"));
        using var worker = await StartWorkerAsync();
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!1L.Equals(await CountEventsAsync(organization, "processed_at IS NOT NULL")) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, Token);
        }

        Assert.Equal(1L, await CountEventsAsync(organization, "processed_at IS NOT NULL"));
        Assert.Empty(await mail.ReadAsync(stranger));
        await worker.StopAsync(Token);
    }

    [Fact]
    public async Task RepeatedRequestsDoNotFloodTheMailbox()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();

        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);
        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);

        // Both requests leave an event, so timing does not tell a member from a stranger. One of them has a recipient.
        Assert.Equal(2L, await CountEventsAsync(organization, "true"));
        Assert.Equal(1L, await CountEventsAsync(organization, HasRecipient));

        api.Clock.Advance(TimeSpan.FromMinutes(10));
        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);
        Assert.Equal(2L, await CountEventsAsync(organization, HasRecipient));
    }

    [Theory]
    [InlineData("password_hash = NULL")]
    [InlineData("email_confirmed = false")]
    public async Task AccountThatCannotSignInWithAPasswordGetsNoLink(string change)
    {
        var organization = await TestOrganization.CreateAsync(database);
        await organization.ExecuteAsync(
            $"UPDATE identity.users SET {change} WHERE email = $1", organization.AdminEmail);
        await using var api = new ApiHost(database, keys);
        using var browser = api.CreateBrowser();

        await RequestAsync(browser, Forgot, organization, organization.AdminEmail);

        Assert.Equal(1L, await CountEventsAsync(organization, "true"));
        Assert.Equal(0L, await CountEventsAsync(organization, HasRecipient));
    }

    [Fact]
    public async Task AddressIsConfirmedWithTheMailedLinkInTheLanguageOfThePerson()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await organization.ExecuteAsync(
            "UPDATE identity.users SET email_confirmed = false, locale = 'tr' WHERE email = $1", organization.AdminEmail);
        await using var api = new ApiHost(database, keys);
        using var worker = await StartWorkerAsync();
        using var browser = api.CreateBrowser();
        using var before = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, before.StatusCode);

        await RequestAsync(
            browser, "/api/v1/auth/email/request-confirmation", organization, organization.AdminEmail);
        var received = (await mail.WaitAsync(organization.AdminEmail, 1))[0];
        Assert.Equal("E-posta adresinizi onaylayın", received.Subject);
        var link = received.ReadLink("/verify-email");
        using var confirmed = await browser.PostAsync(
            "/api/v1/auth/email/confirm",
            new { organization = link["organization"], userId = link["user"], token = link["token"] });

        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using var after = await browser.SignInAsync(
            organization.Slug, organization.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, after.StatusCode);
        await worker.StopAsync(Token);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task<BrowserClient> SignInAsync(ApiHost api, TestOrganization organization, string email)
    {
        var browser = api.CreateBrowser();
        using var response = await browser.SignInAsync(organization.Slug, email, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return browser;
    }

    private static Task<HttpResponseMessage> SignInWithCodeAsync(
        BrowserClient browser, TestOrganization organization, string password, string code) =>
        browser.PostAsync(
            "/api/v1/auth/local/sign-in",
            new { organization = organization.Slug, email = organization.AdminEmail, password, code });

    private static async Task RequestAsync(
        BrowserClient browser, string path, TestOrganization organization, string email)
    {
        using var response = await browser.PostAsync(path, new { organization = organization.Slug, email });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    private static Task<object?> CountEventsAsync(TestOrganization organization, string condition) =>
        organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = 'password.reset_requested' AND "
            + condition, organization.Id);

    private async Task<IHost> StartWorkerAsync(params KeyValuePair<string, string?>[] changes)
    {
        // The last value of a setting counts.
        var settings = database.WorkerSettings.Concat(mail.Settings).Append(new("DataProtection:KeysPath", keys))
            .Concat(changes);
        var worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        return worker;
    }
}
