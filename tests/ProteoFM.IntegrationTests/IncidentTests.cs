using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class IncidentTests(DatabaseFixture database, StorageFixture storage)
    : SecurityTestBase(database), IClassFixture<StorageFixture>
{
    private static readonly (HttpStatusCode, string) OwnReview = (HttpStatusCode.Conflict, "incident.own_review");

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task AnIncidentIsAnsweredResolvedAndClosedByTheSupervisor()
    {
        var recorded = await RecordAsync();
        var id = IdOf(recorded);
        Assert.Equal(("Open", "High"), (StateOf(recorded), TextOf(recorded.GetProperty("item"), "severity")));

        var answered = await RespondAsync(Relief, id);
        var resolved = await ResolveAsync(Guard, id);
        var seen = await Supervisor.Client.ReadAsync($"{Incidents}/{id}");
        var closed = await ReviewAsync(Supervisor, id, isAccepted: true);

        Assert.Equal(HttpStatusCode.OK, answered.Status);
        Assert.Equal("Resolved", StateOf(resolved.Body));
        Assert.False(resolved.Body.GetProperty("canReview").GetBoolean());
        Assert.True(seen.GetProperty("canReview").GetBoolean());
        Assert.Equal((HttpStatusCode.OK, "Closed"), (closed.Status, StateOf(closed.Body)));
        Assert.Equal(["Response", "Resolution", "Reviewed"], KindsOf(closed.Body));
        Assert.Empty(ItemsOf(await Guard.Client.ReadAsync(Incidents)));
        Assert.Single(ItemsOf(await Guard.Client.ReadAsync($"{Incidents}?includesClosed=true")));
        Assert.Equal(WrongIncidentState, (await RespondAsync(Guard, id)).Refusal);
        Assert.Equal(WrongIncidentState, (await AddFileAsync(Guard, id)).Refusal);
    }

    [Fact]
    public async Task TheReviewSendsAnIncidentBackWithItsReason()
    {
        var id = IdOf(await RecordAsync());
        await ResolveAsync(Guard, id);

        var silent = await ReviewAsync(Supervisor, id, isAccepted: false);
        var returned = await ReviewAsync(Supervisor, id, isAccepted: false, "The door is still open.");

        Assert.Equal(["text"], silent.Fields);
        Assert.Equal((HttpStatusCode.OK, "Open"), (returned.Status, StateOf(returned.Body)));
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(Guard, id)).Status);
    }

    [Fact]
    public async Task NobodyReviewsWhatTheyRecordedOrAnswered()
    {
        var own = IdOf(await RecordAsync(Supervisor));
        await ResolveAsync(Guard, own);
        var answered = IdOf(await RecordAsync());
        await RespondAsync(Supervisor, answered);
        await ResolveAsync(Guard, answered);

        Assert.Equal(OwnReview, (await ReviewAsync(Supervisor, own, isAccepted: true)).Refusal);
        Assert.Equal(OwnReview, (await ReviewAsync(Supervisor, answered, isAccepted: true)).Refusal);
        Assert.Equal(Forbidden, (await ReviewAsync(Relief, answered, isAccepted: true)).Refusal);
    }

    [Fact]
    public async Task OnlyAResolvedIncidentIsReviewedAndOnlyAsItWasSeen()
    {
        var id = IdOf(await RecordAsync());

        Assert.Equal(WrongIncidentState, (await ReviewAsync(Supervisor, id, isAccepted: true)).Refusal);
        await ResolveAsync(Guard, id);
        var old = await Supervisor.Client.PostAsync($"{Incidents}/{id}/review", new { version = 1, isAccepted = true });

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), old.Refusal);
        Assert.Equal(WrongIncidentState, (await ResolveAsync(Guard, id)).Refusal);
    }

    [Fact]
    public async Task EvidenceIsKeptWithTheIncident()
    {
        var id = IdOf(await RecordAsync());

        var added = await AddFileAsync(Guard, id);

        Assert.True(added.Status == HttpStatusCode.Created, $"file: {added.Status} {added.Body}");
        var piece = Assert.Single(added.Body.GetProperty("files").EnumerateArray());
        await Organization.PassFilesAsync();
        Assert.NotEmpty(await Relief.Client.ReadBytesAsync($"files/{IdOf(piece.GetProperty("file"))}/content"));
    }

    [Fact]
    public async Task ARecordNeedsWordsAPlaceOfTheSiteAndATimeThatIsOver()
    {
        var other = await Admin.AddFacilityAsync("OTHER");
        object Body(Guid facility, Guid? location, string title, DateTimeOffset? at) => new
        {
            facilityId = facility,
            locationId = location,
            severity = "Low",
            title,
            description = Description,
            occurredAt = at,
        };

        var empty = await Guard.Client.PostAsync(
            Incidents, Body(Organization.FacilityId, null, " ", Api.Clock.GetUtcNow().AddHours(1)));
        var foreign = await Guard.Client.PostAsync(Incidents, Body(other, null, Title, null));

        Assert.Equal(["occurredAt", "title"], empty.Fields.Order());
        Assert.Equal(["facilityId"], foreign.Fields);
        Assert.Equal(HttpStatusCode.Created, (await Guard.Client.PostAsync(
            Incidents, Body(Organization.FacilityId, null, Title, Api.Clock.GetUtcNow().AddHours(-1)))).Status);
    }

    [Fact]
    public async Task TheReportShowsHowFastIncidentsWereAnswered()
    {
        var first = IdOf(await RecordAsync());
        await RecordAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(6));
        await RespondAsync(Relief, first);

        var row = Assert.Single((await Supervisor.Client.ReadAsync("reports/incidents")).EnumerateArray());

        Assert.Equal("High", TextOf(row, "severity"));
        Assert.Equal((2, 1, 2), (Number(row, "incidents"), Number(row, "answered"), Number(row, "open")));
        Assert.Equal((6d, 6d), (row.GetProperty("averageMinutes").GetDouble(), row.GetProperty("longestMinutes").GetDouble()));

        // It takes the right to see reports as well as the right to open incidents, at the same site.
        Assert.Equal(Forbidden, (await Guard.Client.GetAsync("reports/incidents")).Refusal);
        var planner = await SignInAsync("planner", Role.Planner);
        Assert.Equal(Forbidden, (await planner.Client.GetAsync("reports/incidents")).Refusal);
        await Organization.GrantAsync(planner.Member, await Admin.AddFacilityAsync("OTHER"), Role.SecurityGuard);
        Assert.Empty((await planner.Client.ReadAsync("reports/incidents")).EnumerateArray());
    }

    private static int Number(JsonElement row, string name) => row.GetProperty(name).GetInt32();
}
