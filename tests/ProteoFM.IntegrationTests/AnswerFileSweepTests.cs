using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Files;

namespace ProteoFM.IntegrationTests;

/// <summary>Photos for a request that nobody sent leave the database and the store after a day.</summary>
[Collection(nameof(RunsAlone))]
public sealed class AnswerFileSweepTests(DatabaseFixture database, StorageFixture storage)
    : FileUpkeepTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Age = "UPDATE org.files SET created_at = now() - interval '25 hours' WHERE id = $1";

    [Fact]
    public async Task OnlyAPhotoThatWaitedForADayIsDeleted()
    {
        var (old, young, document) = (await UploadAnswerAsync(), await UploadAnswerAsync(), await UploadAsync());
        await ReadAsync(Age, old);
        await ReadAsync(Age, document);

        await using (var worker = CreateWorker())
        {
            while (await worker.GetRequiredService<AnswerFileSweep>().RunAsync(Token) > 0)
            {
            }
        }

        await DeliverAsync();
        await CleanUpAsync();

        Assert.False(await ExistsAsync(old));
        Assert.True(await ExistsAsync(young));
        Assert.True(await ExistsAsync(document));
        string[] kept = [KeyOf(young), PreviewKeyOf(young), KeyOf(document)];
        Assert.Equal(kept.Order(StringComparer.Ordinal), (await Storage.ListAsync(Organization.Id)).Order(StringComparer.Ordinal));
    }

    private async Task<Guid> UploadAnswerAsync()
    {
        using var body = new ByteArrayContent(TestImages.Photo())
        {
            Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") },
        };
        var file = await Admin.PostAsync("request-catalog/files?name=photo", body);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        return file.Id;
    }

    private async Task<bool> ExistsAsync(Guid file) =>
        await ReadAsync("SELECT count(*) FROM org.files WHERE id = $1", file) is 1L;
}
