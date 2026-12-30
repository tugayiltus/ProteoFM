using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Who sees the people who share, what they see, and that it is noted.</summary>
public sealed class LiveBoardTests(DatabaseFixture database) : LocationSharingTestBase(database)
{
    private const string Right = "ViewLiveLocations";
    private const int MostConnections = 8;

    private string Board => $"dispatch/live?facilityId={Organization.FacilityId}";

    private string Stream => $"dispatch/live/stream?facilityId={Organization.FacilityId}";

    [Fact]
    public async Task WithoutADecisionTheBoardSaysThatNothingIsCollected()
    {
        var board = await Admin.ReadAsync(Board);

        Assert.False(board.GetProperty("isCollecting").GetBoolean());
        Assert.Empty(board.GetProperty("people").EnumerateArray());
    }

    [Fact]
    public async Task TheBoardShowsThePeopleWhoShareNow()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await SignInAsync("ben", Role.Technician);
        await StoreAsync(ada.Client, accuracyMeters: 450);

        var row = Assert.Single(await PeopleAsync());
        var point = row.GetProperty("point");

        Assert.Equal(ada.Member, row.GetProperty("person").GetProperty("id").GetGuid());
        Assert.Equal(450, point.GetProperty("accuracyMeters").GetDouble());
        Assert.True(point.GetProperty("isInaccurate").GetBoolean());
        Assert.False(point.GetProperty("isOld").GetBoolean());

        Api.Clock.Advance(TimeSpan.FromMinutes(4));
        Assert.True(Assert.Single(await PeopleAsync()).GetProperty("point").GetProperty("isOld").GetBoolean());
    }

    [Fact]
    public async Task ABreakHidesThePositionAndTheEndHidesThePerson()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        await TellAsync(ada.Client, "pause");

        var paused = Assert.Single(await PeopleAsync());
        Assert.True(paused.GetProperty("isPaused").GetBoolean());
        Assert.Equal(JsonValueKind.Null, paused.GetProperty("point").ValueKind);

        // The place from before the break does not come back with the end of the break.
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await TellAsync(ada.Client, "resume");
        Assert.Equal(JsonValueKind.Null, Assert.Single(await PeopleAsync()).GetProperty("point").ValueKind);

        await TellAsync(ada.Client, "stop");
        Assert.Empty(await PeopleAsync());
    }

    [Fact]
    public async Task NobodyIsShownAfterTheShiftOrWithoutTheConsentToTheNewDecision()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);

        await PublishAsync(samplingSeconds: 120);
        Assert.Empty(await PeopleAsync());
        var consent = await ada.Client.PostAsync($"{Own}/consent", new { policyNumber = await PolicyNumberAsync() });
        Assert.Equal(HttpStatusCode.OK, consent.Status);
        Assert.Single(await PeopleAsync());

        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Empty(await PeopleAsync());
    }

    [Fact]
    public async Task OnlyTheOwnPermissionAtTheSiteOpensTheBoardAndTheStream()
    {
        await PublishAsync();
        var planner = await SignInAsync("plan", Role.Planner);
        var elsewhere = await SignInAsync("else", Role.Planner);
        await GiveOwnRoleAsync(elsewhere, "Watch elsewhere", await Admin.AddFacilityAsync("OTHER"), Right);

        foreach (var path in new[] { Board, Stream })
        {
            Assert.Equal(Forbidden, (await planner.Client.GetAsync(path)).Refusal);
            Assert.Equal(Forbidden, (await elsewhere.Client.GetAsync(path)).Refusal);
        }

        await GiveOwnRoleAsync(planner, "Watch", Right);
        Assert.Equal(HttpStatusCode.OK, (await planner.Client.GetAsync(Board)).Status);
        Assert.Equal(
            NotFound, (await Admin.GetAsync($"dispatch/live?facilityId={Guid.NewGuid()}")).Refusal);
    }

    [Fact]
    public async Task ADecisionForTheOrganizationClosesTheBoardToPeopleOfOneSite()
    {
        var planner = await SignInAsync("plan", Role.Planner);
        await GiveOwnRoleAsync(planner, "Watch", Right);
        await PublishAsync(audience: "Organization");

        Assert.Equal(Forbidden, (await planner.Client.GetAsync(Board)).Refusal);
        Assert.Equal(Forbidden, (await planner.Client.GetAsync(Stream)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync(Board)).Status);
    }

    [Fact]
    public async Task ThePersonSeesWhoHasLooked()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        var planner = await SignInAsync("plan", Role.Planner);
        await GiveOwnRoleAsync(planner, "Watch", Right);
        Assert.Empty(ItemsOf(await ada.Client.ReadAsync($"{Own}/looks")));

        await planner.Client.ReadAsync(Board);
        await planner.Client.ReadAsync(Board);

        var looks = ItemsOf(await ada.Client.ReadAsync($"{Own}/looks"));
        Assert.All(looks, look => Assert.Equal(planner.Member, look.GetProperty("viewer").GetProperty("id").GetGuid()));

        // Looks within the same minutes count together. The clock may have passed a border between the two.
        Assert.Equal(2, looks.Sum(look => look.GetProperty("count").GetInt32()));
        Assert.Empty(ItemsOf(await planner.Client.ReadAsync($"{Own}/looks")));
    }

    [Fact]
    public async Task TheOwnLookIsNotNoted()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await GiveOwnRoleAsync(ada, "Watch", Right);

        Assert.Single((await ada.Client.ReadAsync(Board)).GetProperty("people").EnumerateArray());

        Assert.Equal(0L, await CountAsync("sharing_looks"));
    }

    [Fact]
    public async Task TheStreamTellsAChangeWithoutAnyPosition()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        using var browser = await Api.SignInAsync(Organization);
        using var live = await LiveConnection.OpenAsync(Api, Organization, browser, Stream);
        Assert.Equal((HttpStatusCode.OK, "text/event-stream"), (live.Status, live.ContentType));
        await live.WaitAsync("Changed");

        await StoreAsync(ada.Client);

        var signal = await live.WaitAsync("Changed");
        Assert.Equal(["kind"], signal.EnumerateObject().Select(field => field.Name));
        Assert.Equal(0L, await CountAsync("sharing_looks"));
    }

    [Fact]
    public async Task ALostRightEndsTheStream()
    {
        await PublishAsync();
        var planner = await SignInAsync("plan", Role.Planner);
        await GiveOwnRoleAsync(planner, "Watch", Right);
        using var browser = await Api.SignInAsync(Organization, planner.Email);
        using var live = await LiveConnection.OpenAsync(Api, Organization, browser, Stream);
        await live.WaitAsync("Alive");

        await Organization.ExecuteAsync(
            "DELETE FROM identity.role_profile_grants WHERE membership_id = $1", planner.Member);

        await live.WaitAsync("Ended");
        Assert.Null(await live.ReadAsync());
        Assert.Equal(Forbidden, (await planner.Client.GetAsync(Stream)).Refusal);
    }

    [Fact]
    public async Task SigningOutEndsTheStream()
    {
        using var browser = await Api.SignInAsync(Organization);
        using var live = await LiveConnection.OpenAsync(Api, Organization, browser, Stream);
        await live.WaitAsync("Alive");

        using var left = await browser.PostAsync("/api/v1/auth/sign-out");

        Assert.True(left.IsSuccessStatusCode);
        await live.WaitAsync("Ended");
    }

    [Fact]
    public async Task APersonHasTheSameNumberOfPlacesForMessagesAndForTheBoard()
    {
        using var browser = await Api.SignInAsync(Organization);
        var open = new List<LiveConnection>();
        try
        {
            for (var number = 0; number < MostConnections; number++)
            {
                open.Add(await LiveConnection.OpenAsync(
                    Api, Organization, browser, number % 2 == 0 ? Stream : "messages/live"));
                Assert.Equal(HttpStatusCode.OK, open[number].Status);
            }

            Assert.Equal(
                (HttpStatusCode.Conflict, "sharing.too_many_connections"), (await Admin.GetAsync(Stream)).Refusal);
        }
        finally
        {
            open.ForEach(connection => connection.Dispose());
        }
    }

    [Fact]
    public async Task ARefusedDevicePermissionDoesNotStopAnAssignmentByHand()
    {
        await PublishAsync();
        var ada = await SignInAsync("ada", Role.Technician);
        await AddRunningShiftAsync(ada.Member);

        // The phone has refused, so the person never starts. Nothing else knows about it or needs a position.
        var work = await CreateWorkAsync(ada.Member);

        Assert.Equal(
            ada.Member,
            await Organization.ExecuteAsync("SELECT assignee_id FROM org.work_orders WHERE id = $1", work));
        Assert.Empty(await PeopleAsync());
    }

    private async Task<List<JsonElement>> PeopleAsync() =>
        [.. (await Admin.ReadAsync(Board)).GetProperty("people").EnumerateArray()];
}
