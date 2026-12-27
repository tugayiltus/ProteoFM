using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A zone with three places that carry labels, a procedure with both photos, and helpers to clean them.</summary>
public abstract class CleaningTestBase(DatabaseFixture database, StorageFixture storage) : InspectionRoundTestBase(database)
{
    protected const string CleaningPrograms = "cleaning/programs";
    protected const string CleaningRounds = "cleaning/rounds";

    private const string Jpeg = "image/jpeg";

    protected static readonly Guid Before = new("00000200-0000-0000-0000-000000000005");
    protected static readonly Guid After = new("00000200-0000-0000-0000-000000000006");

    protected static readonly (HttpStatusCode, string) WrongPlace =
        (HttpStatusCode.UnprocessableEntity, "cleaning.wrong_place");

    protected static readonly (HttpStatusCode, string) NotConfirmed = (HttpStatusCode.Conflict, "cleaning.not_confirmed");
    protected static readonly (HttpStatusCode, string) NotToCheck = (HttpStatusCode.Conflict, "cleaning.not_to_check");

    private readonly Dictionary<string, string> codes = [];

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    protected Guid Zone { get; private set; }

    /// <summary>The kitchen, the office and the lobby, in the order of the rounds.</summary>
    protected IReadOnlyList<Guid> Places { get; private set; } = [];

    /// <summary>Asks whether the place is clean, and for a photo before and one after the work.</summary>
    protected Guid Procedure { get; private set; }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Zone = await AddPlaceAsync("ZONE", Organization.FacilityId);
        Places = [await AddAreaAsync("KITCHEN"), await AddAreaAsync("OFFICE"), await AddAreaAsync("LOBBY")];
        Procedure = await PublishedWithAsync(
            new { type = "yesNo", id = Seal, phase = "Work", label = "Is it clean?", isRequired = true },
            PhotoField(Before, "Start"), PhotoField(After, "HandOver"));
    }

    protected static object PhotoField(Guid id, string phase, bool isRequired = true) => new
    {
        type = "photo",
        id,
        phase,
        label = "The place",
        isRequired,
        contentTypes = new[] { Jpeg },
        largestBytes = 5_000_000,
    };

    protected async Task<Guid> AddAreaAsync(string code)
    {
        var created = await Admin.PostAsync("locations", new { kind = "Area", parentId = Zone, code, name = code });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        codes[code] = await LabelAsync(created.Id);
        return created.Id;
    }

    /// <summary>A new label takes the place of the one before.</summary>
    protected async Task<string> LabelAsync(Guid place)
    {
        var label = await Planner.PostAsync($"locations/{place}/labels", new { });
        Assert.Equal(HttpStatusCode.Created, label.Status);
        return TextOf(label.Body, "code")!;
    }

    /// <summary>The first label of a place.</summary>
    protected string CodeOf(string place) => codes[place];

    /// <summary>What a program of cleaning says besides its rounds.</summary>
    protected Dictionary<string, object?> Terms(string shift = "Early") => new()
    {
        ["zoneId"] = Zone,
        ["shift"] = shift,
        ["products"] = new[] { "Neutral cleaner" },
        ["equipment"] = new[] { "Mop", "Bucket" },
    };

    protected object[] Stops(params Guid[] places) =>
        [.. (places is [] ? Places : places).Select(place => Stop(Procedure, place))];

    protected Task<Answer> TryAddCleaningAsync(Dictionary<string, object?> terms, Dictionary<string, object?> cleaning) =>
        Planner.PostAsync(CleaningPrograms, new { facilityId = Organization.FacilityId, terms, cleaning });

    protected async Task<Answer> AddCleaningAsync(string shift = "Early", params Guid[] places)
    {
        var created = await TryAddCleaningAsync(Daily(Stops(places)), Terms(shift));
        Assert.True(created.Status == HttpStatusCode.Created, $"program: {created.Status} {created.Body}");
        return created;
    }

    protected async Task<JsonElement> StartCleaningAsync(Guid program)
    {
        var started = await Walker.PostAsync($"{CleaningPrograms}/{program}/rounds", new { });
        Assert.True(started.Status == HttpStatusCode.Created, $"round: {started.Status} {started.Body}");
        return started.Body;
    }

    /// <summary>A new program with these places, or with all three, and its first round.</summary>
    protected async Task<JsonElement> StartedCleaningAsync(params Guid[] places) =>
        await StartCleaningAsync((await AddCleaningAsync(places: places)).Id);

    protected Task<JsonElement> CleaningAsync(JsonElement round) => CleaningAsync(IdOf(round));

    protected Task<JsonElement> CleaningAsync(Guid round) => Planner.ReadAsync($"{CleaningRounds}/{round}");

    protected static JsonElement StopOf(JsonElement round, int index) => StopsOf(round)[index].GetProperty("stop");

    protected static string? StateOf(JsonElement round) => TextOf(ItemOf(round), "state");

    protected static Task<Answer> ConfirmAsync(OrganizationClient person, JsonElement round, int index, string code)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(AddressOf(round, index) + "/confirm", new { code });
    }

    protected static Task<Answer> LeaveOutAsync(
        OrganizationClient person, JsonElement round, int index, string reason = "The door is locked.")
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(AddressOf(round, index) + "/leave-out", new { reason });
    }

    protected static Task<Answer> CheckAsync(
        OrganizationClient person, JsonElement round, string verdict = "Accepted", string? reason = null,
        params Guid[] checkpointIds)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync($"{CleaningRounds}/{IdOf(round)}/check", new { verdict, reason, checkpointIds });
    }

    /// <summary>Confirms a place with its label.</summary>
    /// <returns>The inspection that it opened.</returns>
    protected async Task<Guid> ArriveAsync(OrganizationClient person, JsonElement round, int index)
    {
        var place = StopOf(round, index).GetProperty("path").EnumerateArray().Last().GetString()!;
        var arrived = await ConfirmAsync(person, round, index, codes[place]);
        Assert.True(arrived.Status == HttpStatusCode.Created, $"confirm: {arrived.Status} {arrived.Body}");
        return arrived.Id;
    }

    /// <summary>Confirms a place, takes both photos, answers the question and hands it in.</summary>
    /// <returns>The inspection.</returns>
    protected async Task<Guid> CleanAsync(JsonElement round, int index, bool isClean = true)
    {
        var inspection = await PrepareAsync(round, index, isClean);
        await SubmitAsync(inspection);
        return inspection;
    }

    /// <summary>Does everything at a place but the hand-in.</summary>
    protected async Task<Guid> PrepareAsync(JsonElement round, int index, bool isClean = true)
    {
        var inspection = await ArriveAsync(Walker, round, index);
        await SendPhotoAsync(inspection, Before);
        var answered = await AnswerAsync(Walker, inspection, Seal, 0, YesNo(Seal, isClean));
        Assert.True(answered.Status == HttpStatusCode.OK, $"answer: {answered.Status} {answered.Body}");
        await SendPhotoAsync(inspection, After);
        await Organization.PassFilesAsync();
        return inspection;
    }

    protected async Task SubmitAsync(Guid inspection)
    {
        var handedIn = await StepAsync(Walker, inspection, "submit");
        Assert.True(handedIn.Status == HttpStatusCode.OK, $"hand-in: {handedIn.Status} {handedIn.Body}");
    }

    protected async Task SendPhotoAsync(Guid inspection, Guid field)
    {
        using var body = new ByteArrayContent(TestImages.Photo());
        body.Headers.ContentType = new MediaTypeHeaderValue(Jpeg);
        var sent = await Walker.PostAsync($"{Inspections}/{inspection}/evidence?field={field}&name=place.jpg", body);
        Assert.True(sent.Status == HttpStatusCode.OK, $"evidence: {sent.Status} {sent.Body}");
    }

    /// <summary>What a refusal says about a field.</summary>
    protected static string? FaultOf(Answer refused, string field)
    {
        ArgumentNullException.ThrowIfNull(refused);
        return refused.Body.GetProperty("errors").GetProperty(field).EnumerateArray().Single().GetString();
    }

    private static string AddressOf(JsonElement round, int index) =>
        $"{CleaningRounds}/{IdOf(round)}/checkpoints/{IdOf(StopOf(round, index))}";
}
