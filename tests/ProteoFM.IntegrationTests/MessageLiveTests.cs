using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The live connection carries only positions. The messages come through the ordinary address.</summary>
public sealed class MessageLiveTests(DatabaseFixture database) : MessagingTestBase(database)
{
    private const int MostConnections = 8;
    private static readonly int[] EveryDay = [1, 2, 3, 4, 5, 6, 7];

    [Fact]
    public async Task ANewMessageArrivesAsAPosition()
    {
        var id = await OpenAsync(Ada, Ben);
        using var live = await FollowAsync(Ben);
        Assert.Equal((id, 0L), PositionOf(await live.WaitAsync("Position")));

        await WriteAsync(Ada, id);

        var signal = await live.WaitAsync("Position");
        Assert.Equal((id, 1L), PositionOf(signal));
        Assert.DoesNotContain(Words, signal.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(Words, TextOf(Assert.Single(await HistoryAsync(Ben, id, "?after=0")), "text"));

        // Another window of the same person learns what was read here.
        await ReadUpToAsync(Ben, id, 1);
        Assert.Equal(1L, (await live.WaitAsync("Position")).GetProperty("readSequence").GetInt64());
    }

    [Fact]
    public async Task ANewConnectionBeginsWithEveryPosition()
    {
        var (_, group) = await OpenDepartmentAsync(Ada, Ben);
        var direct = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, group);
        using (var first = await FollowAsync(Ben))
        {
            await first.WaitAsync("Alive");
        }

        // All of this happens while nobody is connected.
        await WriteAsync(Ada, group, "Two");
        await WriteAsync(Ada, group, "Three");
        await WriteAsync(Ada, direct);
        using var live = await FollowAsync(Ben);

        var positions = new[] { PositionOf(await live.WaitAsync("Position")), PositionOf(await live.WaitAsync("Position")) };
        Assert.Equal(new[] { (group, 3L), (direct, 1L) }.Order(), positions.Order());
        Assert.Equal(["Two", "Three"], (await HistoryAsync(Ben, group, "?after=1")).Select(row => TextOf(row, "text")));
    }

    [Fact]
    public async Task APersonHasALimitedNumberOfConnections()
    {
        using var browser = await Api.SignInAsync(Organization, Ben.Email);
        var open = new List<LiveConnection>();
        try
        {
            for (var number = 0; number < MostConnections; number++)
            {
                open.Add(await LiveConnection.OpenAsync(Api, Organization, browser));
                Assert.Equal(HttpStatusCode.OK, open[^1].Status);
            }

            Assert.Equal(
                (HttpStatusCode.Conflict, "message.too_many_connections"),
                (await Ben.Client.GetAsync("messages/live")).Refusal);

            // Another person has places of their own, and a closed window gives its place back.
            using var other = await FollowAsync(Ada);
            open[0].Dispose();
            open.RemoveAt(0);
            open.Add(await OpenWhenFreeAsync(browser));
        }
        finally
        {
            open.ForEach(connection => connection.Dispose());
        }
    }

    [Fact]
    public async Task WithoutANewSignAPersonIsNotOnlineAnyMore()
    {
        var id = await OpenAsync(Ada, Ben);
        Assert.False((await StateAsync(id, Ben)).IsOnline);
        Assert.Equal(JsonValueKind.Null, (await RowAsync(id, Ben)).GetProperty("lastSeenAt").ValueKind);
        var signed = Api.Clock.GetUtcNow();
        using (var live = await FollowAsync(Ben))
        {
            await live.WaitAsync("Alive");
            Assert.True((await StateAsync(id, Ben)).IsOnline);
        }

        // Nobody signs off when a connection breaks. The last sign gets old.
        Api.Clock.Advance(TimeSpan.FromSeconds(91));

        Assert.False((await StateAsync(id, Ben)).IsOnline);
        var seen = (await RowAsync(id, Ben)).GetProperty("lastSeenAt").GetDateTimeOffset();
        Assert.InRange(seen, signed.AddMilliseconds(-1), signed.AddMilliseconds(1));
    }

    [Fact]
    public async Task TheDutyDoesNotFollowTheConnection()
    {
        var id = await OpenAsync(Ada, Ben);
        await AddRunningShiftAsync(Ada.Member);
        using var live = await FollowAsync(Ben);
        await live.WaitAsync("Alive");

        Assert.Equal((false, "OnDuty"), await StateAsync(id, Ada));
        Assert.Equal((true, "Unknown"), await StateAsync(id, Ben));

        var now = Api.Clock.GetUtcNow();
        var absent = await Admin.PostAsync(
            $"workforce/{Ada.Member}/absences", new { startsAt = now.AddHours(-1), endsAt = now.AddHours(1) });
        Assert.True(absent.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"absence: {absent.Status} {absent.Body}");
        Assert.Equal((false, "OffDuty"), await StateAsync(id, Ada));
    }

    private static (Guid Conversation, long Last) PositionOf(JsonElement signal) =>
        (signal.GetProperty("conversationId").GetGuid(), signal.GetProperty("lastSequence").GetInt64());

    private async Task<LiveConnection> OpenWhenFreeAsync(BrowserClient browser)
    {
        // The server notices the closed window a moment later.
        const int Tries = 100;
        for (var attempt = 0; attempt < Tries; attempt++)
        {
            var next = await LiveConnection.OpenAsync(Api, Organization, browser);
            if (next.Status == HttpStatusCode.OK)
            {
                return next;
            }

            next.Dispose();
            await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
        }

        throw new InvalidOperationException("The place of the closed connection did not become free.");
    }

    private async Task<(bool IsOnline, string? Duty)> StateAsync(Guid conversation, Person person)
    {
        var row = await RowAsync(conversation, person);
        return (row.GetProperty("isOnline").GetBoolean(), TextOf(row, "duty"));
    }

    private async Task<JsonElement> RowAsync(Guid conversation, Person person) => Assert.Single(
        ItemsOf(await Ada.Client.ReadAsync($"conversations/{conversation}/people")),
        item => item.GetProperty("id").GetGuid() == person.Member);

    /// <summary>A shift of every day from an hour ago to an hour from now, at the time of the site.</summary>
    private async Task AddRunningShiftAsync(Guid member)
    {
        const int Hour = 60;
        const int Day = 24 * Hour;
        var minute = (int)(await Organization.ExecuteAsync(
            "SELECT (extract(hour FROM local) * 60 + extract(minute FROM local))::int "
            + "FROM (SELECT $2 AT TIME ZONE time_zone AS local FROM org.facilities WHERE id = $1) AS site",
            Organization.FacilityId, Api.Clock.GetUtcNow()))!;
        var shift = await Admin.PostAsync("shifts", new
        {
            facilityId = Organization.FacilityId,
            name = "Now",
            startMinute = (minute + Day - Hour) % Day,
            endMinute = (minute + Hour) % Day,
            weekdays = EveryDay,
        });
        Assert.True(shift.Status == HttpStatusCode.Created, $"shift: {shift.Status} {shift.Body}");
        var saved = await Admin.PutAsync(
            $"shifts/{shift.Id}/members", new { version = shift.Version, memberIds = new[] { member } });
        Assert.True(saved.Status == HttpStatusCode.OK, $"members: {saved.Status} {saved.Body}");
    }
}
