using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Two places with labels, a list of questions, and helpers to walk a patrol past them.</summary>
public abstract class PatrolTestBase(DatabaseFixture database) : InspectionRoundTestBase(database)
{
    protected const string PatrolPrograms = "security/patrol-programs";
    protected const string Patrols = "security/patrols";

    protected static readonly (HttpStatusCode, string) WrongPlace =
        (HttpStatusCode.UnprocessableEntity, "patrol.wrong_place");

    protected static readonly (HttpStatusCode, string) NotConfirmed = (HttpStatusCode.Conflict, "patrol.not_confirmed");

    protected static readonly (HttpStatusCode, string) OnlyLeftOut =
        (HttpStatusCode.UnprocessableEntity, "patrol.only_left_out");

    private readonly List<string> codes = [];

    /// <summary>The gate and the yard, in the order of the route.</summary>
    protected IReadOnlyList<Guid> Points { get; private set; } = [];

    protected Guid Questions { get; private set; }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Points = [await AddPointAsync("GATE"), await AddPointAsync("YARD")];
        Questions = await WeighedAsync();
    }

    protected string CodeOf(int point) => codes[point];

    protected static IReadOnlyList<JsonElement> PointsOf(JsonElement patrol) =>
        [.. patrol.GetProperty("points").EnumerateArray()];

    protected static bool HasTime(JsonElement row, string name) => row.GetProperty(name).ValueKind == JsonValueKind.String;

    protected Task<Answer> TryAddRouteAsync(params object[] stops) => Planner.PostAsync(PatrolPrograms, new
    {
        facilityId = Organization.FacilityId,
        terms = Daily(stops),
        patrol = new { shift = "Night" },
    });

    /// <summary>A route past both points.</summary>
    protected async Task<Guid> AddRouteAsync()
    {
        var created = await TryAddRouteAsync(Stop(Questions, Points[0]), Stop(Questions, Points[1]));
        Assert.True(created.Status == HttpStatusCode.Created, $"route: {created.Status} {created.Body}");
        return created.Id;
    }

    protected async Task<JsonElement> StartedPatrolAsync()
    {
        var started = await Walker.PostAsync($"{PatrolPrograms}/{await AddRouteAsync()}/rounds", new { });
        Assert.True(started.Status == HttpStatusCode.Created, $"patrol: {started.Status} {started.Body}");
        return started.Body;
    }

    protected Task<JsonElement> PatrolAsync(JsonElement patrol) => Planner.ReadAsync($"{Patrols}/{IdOf(patrol)}");

    protected static Task<Answer> VisitAsync(OrganizationClient person, JsonElement patrol, int point, string code)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(AddressOf(patrol, point) + "/visit", new { code });
    }

    protected static Task<Answer> LeaveOutAsync(OrganizationClient person, JsonElement patrol, int point)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(AddressOf(patrol, point) + "/leave-out", new { reason = "The gate is blocked." });
    }

    /// <summary>Reads the label, answers the question and hands it in.</summary>
    protected async Task PassAsync(JsonElement patrol, int point)
    {
        var opened = await VisitAsync(Walker, patrol, point, CodeOf(point));
        Assert.True(opened.Status == HttpStatusCode.Created, $"visit: {opened.Status} {opened.Body}");
        var answered = await AnswerAsync(Walker, opened.Id, Seal, 0, YesNo(Seal, true));
        Assert.True(answered.Status == HttpStatusCode.OK, $"answer: {answered.Status} {answered.Body}");
        var handedIn = await StepAsync(Walker, opened.Id, "submit");
        Assert.True(handedIn.Status == HttpStatusCode.OK, $"hand-in: {handedIn.Status} {handedIn.Body}");
    }

    /// <summary>How often the points of this organization were raised.</summary>
    protected Task<object?> MissCountAsync() => Organization.ExecuteAsync(
        "SELECT count(*) FROM org.patrol_misses WHERE tenant_id = $1", Organization.Id);

    protected static Guid PointIdOf(JsonElement patrol, int point) => IdOf(PointsOf(patrol)[point].GetProperty("stop"));

    private async Task<Guid> AddPointAsync(string name)
    {
        var place = await AddPlaceAsync(name, Organization.FacilityId);
        var label = await Admin.PostAsync($"locations/{place}/labels", new { });
        Assert.Equal(HttpStatusCode.Created, label.Status);
        codes.Add(TextOf(label.Body, "code")!);
        return place;
    }

    private static string AddressOf(JsonElement patrol, int point) =>
        $"{Patrols}/{IdOf(patrol)}/checkpoints/{PointIdOf(patrol, point)}";
}
