using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>One link that is misused does not close the other links of its organization for long.</summary>
public sealed class GuestLimitTests(DatabaseFixture database, StorageFixture storage)
    : GuestTestBase(database), IClassFixture<StorageFixture>
{
    private static readonly TimeSpan NextHour = TimeSpan.FromMinutes(61);

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>(storage.Settings)
    {
        ["Guests:MostRequestsPerLink"] = "2",
        ["Guests:MostRequestsPerLinkInADay"] = "3",
        ["Guests:MostRequestsPerDay"] = "4",
        ["Guests:MostPhotosPerLink"] = "2",
        ["Guests:MostPhotosPerLinkInADay"] = "3",
        ["Guests:MostPhotosPerDay"] = "4",
    };

    [Fact]
    public Task RequestsThroughAWithdrawnLinkMakeRoomForTheOthers() =>
        AWithdrawnLinkMakesRoomAsync(link => SendAsGuestAsync(link.Code));

    [Fact]
    public Task PhotosThroughAWithdrawnLinkMakeRoomForTheOthers() =>
        AWithdrawnLinkMakesRoomAsync(link => AddPhotoAsync(link.Code, NewSendKey()));

    private async Task AWithdrawnLinkMakesRoomAsync(Func<OpenLink, Task<Answer>> send)
    {
        var misused = await OpenLinkAsync();
        var other = await OpenLinkAsync();
        await TakenAsync(misused);
        await TakenAsync(misused);
        Api.Clock.Advance(NextHour);
        await TakenAsync(misused);
        Api.Clock.Advance(NextHour);

        // Its hour has room again, but its day is full.
        Assert.Equal(LimitReached, (await send(misused)).Refusal);
        await TakenAsync(other);
        Assert.Equal(LimitReached, (await send(other)).Refusal);

        Assert.Equal(HttpStatusCode.OK, (await RevokeAsync(misused)).Status);
        await TakenAsync(other);

        async Task TakenAsync(OpenLink link)
        {
            var answer = await send(link);
            Assert.True(answer.Status == HttpStatusCode.OK, $"{answer.Status} {answer.Body}");
        }
    }
}
