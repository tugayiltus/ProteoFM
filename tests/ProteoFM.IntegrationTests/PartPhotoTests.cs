using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class PartPhotoTests(DatabaseFixture database, StorageFixture storage)
    : StockTestBase(database), IClassFixture<StorageFixture>
{
    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task APhotoShowsWhichPartItIs()
    {
        var part = await AddPartAsync("PH-1");
        var photo = await UploadAsync(Admin, part, TestImages.Photo(), "image/jpeg");
        Assert.Equal(JsonValueKind.Null, (await PartAsync(part)).GetProperty("photoId").ValueKind);

        await Organization.PassFilesAsync();

        Assert.Equal(HttpStatusCode.Created, photo.Status);
        Assert.Equal(photo.Id, (await PartAsync(part)).GetProperty("photoId").GetGuid());
        Assert.Single(ItemsOf(await Admin.ReadAsync($"parts/{part}/files")));
    }

    [Fact]
    public async Task WhoeverSeesStockSeesThePhotoAndOnlyTheCatalogueChangesIt()
    {
        var part = await AddPartAsync("PH-2");
        var photo = await UploadAsync(Admin, part, TestImages.Photo(), "image/jpeg");
        await Organization.PassFilesAsync();
        var keeper = await SignInAsync("keeper", Role.StoreKeeper);
        var requester = await SignInAsync("requester", Role.Requester);

        Assert.NotEmpty(await keeper.Client.ReadBytesAsync($"files/{photo.Id}/content"));
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync($"parts/{part}/files")).Status);
        Assert.Equal(NotFound, (await requester.Client.GetAsync($"files/{photo.Id}/content")).Refusal);
        Assert.Equal(
            Forbidden, (await UploadAsync(keeper.Client, part, TestImages.Photo(), "image/jpeg")).Refusal);
        Assert.NotEqual(HttpStatusCode.NoContent, (await keeper.Client.DeleteAsync($"files/{photo.Id}")).Status);
    }

    [Fact]
    public async Task APartTakesPicturesOnly()
    {
        var part = await AddPartAsync("PH-3");

        var document = await UploadAsync(Admin, part, TestImages.Pdf, "application/pdf");

        Assert.NotEqual(HttpStatusCode.Created, document.Status);
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"parts/{part}/files")));
    }

    private async Task<JsonElement> PartAsync(Guid part) =>
        (await Admin.ReadAsync($"parts/{part}")).GetProperty("part");

    private static async Task<Answer> UploadAsync(OrganizationClient person, Guid part, byte[] content, string type)
    {
        using var body = new ByteArrayContent(content) { Headers = { ContentType = new MediaTypeHeaderValue(type) } };
        return await person.PostAsync($"parts/{part}/files?name=photo", body);
    }
}
