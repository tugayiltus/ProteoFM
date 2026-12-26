using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The photos of people without an account.</summary>
public sealed class GuestRequestPhotoTests(DatabaseFixture database, StorageFixture storage)
    : GuestTestBase(database), IClassFixture<StorageFixture>
{
    private const string NotSupported = "not_supported";

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(storage.Settings) { ["Guests:MostPhotosPerLink"] = "3" };

    [Fact]
    public async Task APhotoWaitsForTheScanAndBelongsToOneRequest()
    {
        var link = await OpenLinkAsync();
        var key = NewSendKey();
        var added = await AddPhotoAsync(link.Code, key);
        Assert.True(added.Status == HttpStatusCode.OK, $"{added.Status} {added.Body}");
        var photo = added.Id;
        Assert.Equal("Answer Waiting", await StateAsync(photo));

        var stranger = await SendAsGuestAsync(link.Code, photos: [photo]);
        var sent = await SendAsGuestAsync(link.Code, key, photos: [photo]);
        var again = await SendAsGuestAsync(link.Code, key, photos: [photo]);
        var request = await OnlyRequestAsync();
        var early = await Admin.GetAsync($"files/{photo}/content");

        Assert.Equal(["id", "name", "size"], NamesOf(added.Body));
        Assert.Equal(NotSupported, CodeOf(stranger, "photoIds"));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (sent.Status, again.Status));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.files WHERE id = $1 AND work_order_id = $2 AND purpose = 'Request'", photo, request));
        Assert.NotEqual(HttpStatusCode.OK, early.Status);
        using var direct = await Guest.GetAsync($"/api/v1/orgs/{Organization.Id}/files/{photo}/content");
        Assert.Equal(HttpStatusCode.Unauthorized, direct.StatusCode);
    }

    [Fact]
    public async Task ARefusedPhotoIsNotSent()
    {
        var link = await OpenLinkAsync();
        var key = NewSendKey();
        var photo = (await AddPhotoAsync(link.Code, key)).Id;
        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Refused', action_due_at = NULL WHERE id = $1", photo);

        Assert.Equal(NotSupported, CodeOf(await SendAsGuestAsync(link.Code, key, photos: [photo]), "photoIds"));
        Assert.Equal(0, await CountRequestsAsync());
    }

    [Fact]
    public async Task ALinkTakesALimitedNumberOfPhotos()
    {
        var link = await OpenLinkAsync();
        for (var number = 0; number < 3; number++)
        {
            Assert.Equal(HttpStatusCode.OK, (await AddPhotoAsync(link.Code, NewSendKey())).Status);
        }

        Assert.Equal(LimitReached, (await AddPhotoAsync(link.Code, NewSendKey())).Refusal);
        Assert.Equal(3L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.files WHERE tenant_id = $1 AND purpose = 'Answer'", Organization.Id));
    }

    [Fact]
    public async Task ARequestTakesFivePhotosBesideItsForm()
    {
        var link = await OpenLinkAsync();
        Guid[] photos = [.. Enumerable.Range(0, 6).Select(_ => Guid.NewGuid())];

        Assert.Equal(NotSupported, CodeOf(await SendAsGuestAsync(link.Code, photos: photos), "photoIds"));
    }

    private Task<object?> StateAsync(Guid file) => Organization.ExecuteAsync(
        "SELECT purpose || ' ' || scan_state FROM org.files WHERE id = $1", file);
}
