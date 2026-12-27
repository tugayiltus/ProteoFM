using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the worker looks over the files of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class MessageFileTests(DatabaseFixture database, StorageFixture storage)
    : MessagingTestBase(database), IClassFixture<StorageFixture>
{
    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task AFileOpensForTheConversationAfterTheScan()
    {
        var id = await OpenAsync(Ada, Ben);
        var file = await UploadPdfAsync(Ada);
        Assert.Equal(NotFound, (await Ben.Client.GetAsync($"files/{file}/content")).Refusal);

        await WriteAsync(Ada, id, text: null, files: [file]);

        var seen = Assert.Single(Assert.Single(await HistoryAsync(Ben, id)).GetProperty("files").EnumerateArray());
        Assert.Equal((file, "Waiting"), (seen.GetProperty("id").GetGuid(), TextOf(seen, "scanState")));
        Assert.Equal(
            (HttpStatusCode.Conflict, "file.scan_waiting"), (await Ben.Client.GetAsync($"files/{file}/content")).Refusal);

        await ScanAsync();

        Assert.Equal(TestImages.Pdf, await Ben.Client.ReadBytesAsync($"files/{file}/content"));
        var stranger = await SignInAsync("stranger", Role.Planner);
        Assert.Equal(NotFound, (await stranger.Client.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"files/{file}/content")).Refusal);
    }

    [Fact]
    public async Task AHarmfulFileOpensForNobody()
    {
        var id = await OpenAsync(Ada, Ben);
        var harmful = await UploadAsync(
            Ada, "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.7 " + FakeScanner.Threat));
        Assert.Equal(HttpStatusCode.Created, harmful.Status);
        await WriteAsync(Ada, id, files: [harmful.Id]);

        await ScanAsync();

        foreach (var person in new[] { Ada, Ben })
        {
            Assert.Equal(
                (HttpStatusCode.Conflict, "file.scan_refused"),
                (await person.Client.GetAsync($"files/{harmful.Id}/content")).Refusal);
        }
    }

    [Fact]
    public async Task APhotoASoundAndADocumentAreAccepted()
    {
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(Ada, "image/jpeg", TestImages.Photo())).Status);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(Ada, "audio/ogg", TestImages.Sound)).Status);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(Ada, "application/pdf", TestImages.Pdf)).Status);
        Assert.Equal(
            HttpStatusCode.Created, (await UploadAsync(Ada, "application/pdf", TestImages.Pdf)).Status);

        Assert.False((await UploadAsync(Ada, "text/html", "<p>"u8.ToArray())).Status == HttpStatusCode.Created);
        var requester = await SignInAsync("requester", Role.Requester);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await UploadAsync(requester, "application/pdf", TestImages.Pdf)).Refusal);
    }

    [Fact]
    public async Task OnlyAnOwnUnsentFileGoesWithAMessage()
    {
        var id = await OpenAsync(Ada, Ben);
        var file = await UploadPdfAsync(Ada);
        (HttpStatusCode, string) wrong = (HttpStatusCode.UnprocessableEntity, "message.wrong_file");

        Assert.Equal(wrong, (await SendAsync(Ben, id, files: [file])).Refusal);
        Assert.Equal(wrong, (await SendAsync(Ada, id, files: [file, Guid.NewGuid()])).Refusal);

        // What was refused has left no message, no number and the file as it was.
        Assert.Empty(await HistoryAsync(Ada, id));
        Assert.Equal(1L, await WriteAsync(Ada, id, files: [file]));
        Assert.Equal(wrong, (await SendAsync(Ada, id, files: [file])).Refusal);
        Assert.Equal(NotFound, (await Ada.Client.DeleteAsync($"files/{file}")).Refusal);
        Assert.Single(Assert.Single(await HistoryAsync(Ben, id)).GetProperty("files").EnumerateArray());
    }

    [Fact]
    public async Task AnUnsentFileCanBeTakenBackAndElseGoesAfterADay()
    {
        var id = await OpenAsync(Ada, Ben);
        var (back, old, young, sent) =
            (await UploadPdfAsync(Ada), await UploadPdfAsync(Ada), await UploadPdfAsync(Ada), await UploadPdfAsync(Ada));
        Assert.Equal(NotFound, (await Ben.Client.DeleteAsync($"files/{back}")).Refusal);
        Assert.Equal(HttpStatusCode.NoContent, (await Ada.Client.DeleteAsync($"files/{back}")).Status);
        await WriteAsync(Ada, id, files: [sent]);
        await Organization.ExecuteAsync(
            "UPDATE org.files SET created_at = now() - interval '25 hours' WHERE id = ANY($1)", new[] { old, sent });

        await using (var worker = CreateWorker(FakeScanner.Unreachable))
        {
            while (await worker.GetRequiredService<AnswerFileSweep>().RunAsync(Token) > 0)
            {
            }
        }

        var kept = (string)(await Organization.ExecuteAsync(
            "SELECT string_agg(id::text, ' ' ORDER BY id::text) FROM org.files WHERE tenant_id = $1", Organization.Id))!;
        Assert.Equal(new[] { $"{young}", $"{sent}" }.Order(StringComparer.Ordinal), kept.Split(' '));
    }

    private async Task ScanAsync()
    {
        await using var scanner = new FakeScanner();
        await using var worker = CreateWorker(scanner.Settings);
        while (await worker.GetRequiredService<FileScanSweep>().RunAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker(IReadOnlyDictionary<string, string?> scanner) => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings)
            .AddInMemoryCollection(storage.Settings).AddInMemoryCollection(scanner).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddOutboxProcessing()
        .AddFileUpkeep()
        .BuildServiceProvider(validateScopes: true);
}
