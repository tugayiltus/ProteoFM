using System.Net;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(SendsMail))]
public sealed class OnboardingMailTests(DatabaseFixture database, MailFixture mail) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePersonConfirmsTheAddressAndOpensAnOrganization()
    {
        await using var api = new ApiHost(database, keys) { Settings = Founder.Open };
        using var worker = await StartWorkerAsync();
        using var logs = new LogRecorder();
        logs.Listen(api.Services);
        logs.Listen(worker.Services);
        using var founder = new Founder(database, api.CreateBrowser(), $"founder-{Guid.NewGuid():N}@example.test");

        var first = await RegisterAsync(founder);
        var second = await RegisterAsync(founder);
        var message = Assert.Single(await mail.WaitAsync(founder.Email, 1));
        var code = message.ReadLink("/register/confirm")["code"];
        await database.WaitForCodeAsync("identity.registrations", code);
        var confirmed = await founder.ConfirmAsync(code);
        var opened = await founder.OpenAsync($"{Guid.NewGuid()}");

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NoContent], [first.Status, second.Status]);
        Assert.Equal("Bestätigen Sie Ihre E-Mail-Adresse", message.Subject);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.Status);
        Assert.Equal(HttpStatusCode.Created, opened.Status);
        Assert.NotEmpty(logs.Lines);
        Assert.DoesNotContain(logs.Lines, line => line.Contains(code, StringComparison.OrdinalIgnoreCase)
            || line.Contains(founder.Email, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TheNewAdministratorGetsAMessage()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var worker = await StartWorkerAsync();
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var successor = await client.AddMemberAsync("successor", Role.Planner);

        var handed = await client.PostAsync($"members/{successor}/hand-over", new { version = 1 });
        var message = Assert.Single(await mail.WaitAsync($"successor@{organization.Slug}.test", 1));

        Assert.Equal(HttpStatusCode.NoContent, handed.Status);
        Assert.Equal("You are now an administrator of Example", message.Subject);
        Assert.Contains($"organization={organization.Slug}", message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnExpiredRegistrationIsRemoved()
    {
        await using var api = new ApiHost(database, keys) { Settings = Founder.Open };
        using var late = new Founder(database, api.CreateBrowser(), $"late-{Guid.NewGuid():N}@example.test");
        await late.CreateCodeAsync("2020-01-01");
        using var worker = await StartWorkerAsync();

        await WaitUntilRemovedAsync(late);
    }

    [Fact]
    public async Task APausedInstallationSendsNoRegistrationMail()
    {
        await using var api = new ApiHost(database, keys) { Settings = Founder.Open };
        using var waiting = new Founder(database, api.CreateBrowser(), $"waiting-{Guid.NewGuid():N}@example.test");
        using var late = new Founder(database, api.CreateBrowser(), $"late-{Guid.NewGuid():N}@example.test");
        Assert.Equal(HttpStatusCode.NoContent, (await RegisterAsync(waiting)).Status);
        using var worker = await StartWorkerAsync(new KeyValuePair<string, string?>("Outbound:Paused", "true"));

        // The sweep removes before it sends. So the second removal shows that a whole run is over.
        await late.CreateCodeAsync("2020-01-01");
        await WaitUntilRemovedAsync(late);
        await late.CreateCodeAsync("2020-01-01");
        await WaitUntilRemovedAsync(late);

        Assert.Equal(1L, await waiting.ExecuteAsync(
            "SELECT count(*) FROM identity.registrations WHERE email = $1 AND code_hash IS NULL AND mail_attempts = 0 "
            + "AND next_mail_at IS NOT NULL", waiting.Email));
        await waiting.ExecuteAsync("DELETE FROM identity.registrations WHERE email = $1", waiting.Email);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static Task<Answer> RegisterAsync(Founder founder) => OrganizationClient.AnswerAsync(
        founder.Browser.PostAsync("/api/v1/registration", new { email = founder.Email, locale = "de" }));

    private static async Task WaitUntilRemovedAsync(Founder founder)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while ((long)(await founder.ExecuteAsync(
            "SELECT count(*) FROM identity.registrations WHERE email = $1", founder.Email))! > 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
        }
    }

    private async Task<IHost> StartWorkerAsync(params KeyValuePair<string, string?>[] more)
    {
        var settings = database.WorkerSettings.Concat(mail.Settings).Append(new("DataProtection:KeysPath", keys))
            .Concat(more);
        var worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        return worker;
    }
}
