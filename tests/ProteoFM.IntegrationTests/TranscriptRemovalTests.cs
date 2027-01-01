using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>When a voice leaves the installation. Runs alone, because the worker looks over every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class TranscriptRemovalTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : RecordingTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    private const string Age = "UPDATE org.transcripts SET created_at = created_at - interval '8 days' WHERE id = $1";

    [Fact]
    public async Task ADraftGoesAfterAWeekAndTheVoiceOfARequestStays()
    {
        var (old, young, sent) = (await SpokenAsync(Admin), await SpokenAsync(Admin), await SpokenAsync(Admin));
        Assert.Equal(HttpStatusCode.Created, (await ConfirmAsync(Admin, sent, version: 1)).Status);
        await Organization.ExecuteAsync(Age, old);
        await Organization.ExecuteAsync(Age, sent);

        await SweepAsync();
        await DeliverAsync();
        await CleanUpAsync();

        Assert.Equal(NotFound, (await Admin.GetAsync($"{Transcripts}/{old}")).Refusal);
        Assert.Equal(young, (await TranscriptAsync(Admin, young)).GetProperty("id").GetGuid());
        Assert.Equal(sent, (await TranscriptAsync(Admin, sent)).GetProperty("id").GetGuid());
        Assert.Equal((2L, 2L), (await CountAsync("org.transcripts"), await CountAsync("org.files")));
        Assert.Equal(2, (await Storage.ListAsync(Organization.Id)).Count);
    }

    [Fact]
    public async Task TheVoiceOfAPersonGoesWithTheirPersonalData()
    {
        var leaver = await SignInAsync("leaver", Role.Requester);
        var (sent, draft) = (await SpokenAsync(leaver.Client), await SpokenAsync(leaver.Client));
        var request = (await ConfirmAsync(leaver.Client, sent, version: 1, "The tap drips.")).Id;
        var other = await SpokenAsync(Admin);
        using var browser = await Api.SignInAsync(Organization, leaver.Email);
        var confirmation = new Credentials(TestOrganization.Password, null, null);
        var asked = await OrganizationClient.AnswerAsync(
            browser.PostAsync("/api/v1/profile/data-requests", new { kind = "Deletion", confirmation }));
        using var left = await browser.PostAsync("/api/v1/profile/leave", confirmation);
        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);

        var approved = await Admin.PostAsync(
            $"personal-data-requests/{asked.Id}/approve", new { reason = "Because.", version = 1 });

        Assert.True(approved.Status == HttpStatusCode.OK, $"approval: {approved.Status} {approved.Body}");
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.GetAsync($"work-orders/{request}/transcript")).Status);
        var stranger = (await SignInAsync("stranger", Role.Requester)).Client;
        Assert.Equal(NotFound, (await stranger.GetAsync($"work-orders/{request}/transcript")).Refusal);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.transcripts WHERE id = ANY($1)", new[] { sent, draft }));
        Assert.Equal((1L, 1L), (await CountAsync("org.transcripts"), await CountAsync("org.files")));
        Assert.Equal(other, (await TranscriptAsync(Admin, other)).GetProperty("id").GetGuid());
        Assert.Equal("The tap drips.", TextOf(await WorkAsync(request), "description"));
    }

    [Fact]
    public async Task TheWordsStayWhenTheScannerRefusedTheRecording()
    {
        var id = await SpokenAsync(Admin);
        await CorrectAsync(Admin, id, "The tap drips.");
        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Refused', action_due_at = $2 WHERE tenant_id = $1",
            Organization.Id, Api.Clock.GetUtcNow().AddMinutes(-1));

        await CleanUpAsync();

        var draft = await TranscriptAsync(Admin, id);
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("file").ValueKind);
        Assert.Equal("The tap drips.", TextOf(draft, "text"));
        Assert.Equal(0L, await CountAsync("org.files"));
        Assert.Equal(HttpStatusCode.Created, (await ConfirmAsync(Admin, id, version: 2, "The tap drips.")).Status);
    }

    private async Task SweepAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<TranscriptSweep>().RunAsync(Token) > 0)
        {
        }
    }

    /// <summary>The event of a deleted file only notes its content. This takes it out of the store.</summary>
    private async Task CleanUpAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<FileCleanup>().RunAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Storage.Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddFileUpkeep()
        .BuildServiceProvider(validateScopes: true);
}
