using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>How many photos one request of a guest can hold.</summary>
public sealed class GuestPhotoRoomTests(DatabaseFixture database, StorageFixture storage)
    : GuestTestBase(database), IClassFixture<StorageFixture>
{
    private const int MostInForm = 10;
    private const int MostBeside = 5;
    private static readonly string[] Types = ["image/jpeg"];

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task ARequestTakesFivePhotosBesideItsForm()
    {
        var link = await OpenLinkAsync();
        var key = NewSendKey();
        var photos = await AddPhotosAsync(link.Code, key, MostBeside + 1);

        var tooMany = await SendAsGuestAsync(link.Code, key, photos: photos);
        var sent = await SendAsGuestAsync(link.Code, key, photos: photos[..MostBeside]);

        Assert.Equal("not_supported", CodeOf(tooMany, "photoIds"));
        Assert.True(sent.Status == HttpStatusCode.OK, $"{sent.Status} {sent.Body}");
        Assert.Equal(5L, await CountPhotosAsync());
    }

    [Fact]
    public async Task AFullFormAndTheMostPhotosBesideItFitIntoOneRequest()
    {
        Guid[] fields = [.. Enumerable.Range(0, MostInForm).Select(_ => Guid.NewGuid())];
        var service = await AddServiceAsync("Report damage", FormOf([.. fields.Select((id, index) => PhotoField(id, $"Side {index + 1}"))]));
        var link = await OpenLinkAsync(services: service);
        var key = NewSendKey();
        var photos = await AddPhotosAsync(link.Code, key, MostInForm + MostBeside);

        var sent = await SendAsGuestAsync(
            link.Code, key, await VersionOfAsync(service),
            [.. fields.Select((id, index) => new { fieldId = id, fileId = photos[index] })], photos[MostInForm..]);

        Assert.True(sent.Status == HttpStatusCode.OK, $"{sent.Status} {sent.Body}");
        Assert.Equal(15L, await CountPhotosAsync());
    }

    private static object PhotoField(Guid id, string label) => new
    {
        type = "photo",
        id,
        phase = "Start",
        label,
        isRequired = true,
        contentTypes = Types,
        largestBytes = 5_000_000,
    };

    private async Task<Guid[]> AddPhotosAsync(string code, string key, int number)
    {
        var photos = new Guid[number];
        for (var index = 0; index < number; index++)
        {
            var added = await AddPhotoAsync(code, key);
            Assert.True(added.Status == HttpStatusCode.OK, $"{added.Status} {added.Body}");
            photos[index] = added.Id;
        }

        return photos;
    }

    private async Task<long> CountPhotosAsync()
    {
        var request = await OnlyRequestAsync();
        return (long)(await Organization.ExecuteAsync("SELECT count(*) FROM org.files WHERE work_order_id = $1", request))!;
    }
}
