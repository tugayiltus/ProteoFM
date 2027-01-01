using System.Net;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

/// <summary>The message to a new administrator. Runs alone, because its worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class HandOverMailTests(DatabaseFixture database, MailFixture mail) : IClassFixture<MailFixture>, IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheNewAdministratorGetsAMessage()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var successor = await client.AddMemberAsync("successor", Role.Planner);

        // The worker takes the oldest event first, and the other tests leave many of them.
        await organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");

        var handed = await client.PostAsync($"members/{successor}/hand-over", new { version = 1 });
        using var worker = await StartWorkerAsync();
        var message = Assert.Single(await mail.WaitAsync($"successor@{organization.Slug}.test", 1));

        Assert.Equal(HttpStatusCode.NoContent, handed.Status);
        Assert.Equal("You are now an administrator of Example", message.Subject);
        Assert.Contains($"organization={organization.Slug}", message.Text, StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private async Task<IHost> StartWorkerAsync()
    {
        var settings = database.WorkerSettings.Concat(mail.Settings).Append(new("DataProtection:KeysPath", keys));
        var worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        return worker;
    }
}
