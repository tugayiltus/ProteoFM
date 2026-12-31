using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A planner who lets drafts of work orders be made, and corrects and decides them.</summary>
public abstract class SuggestionTestBase(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : RecordingTestBase(database, storage, mail)
{
    protected const string Suggestions = "suggestions";
    protected const string Findings = "findings";
    protected const string Leak = "Water is leaking under the sink.\nThe floor is wet.";
    protected const string Works = "org.work_orders";

    protected static readonly (HttpStatusCode, string) Decided = (HttpStatusCode.Conflict, "suggestion.decided");
    protected static readonly (HttpStatusCode, string) ChoiceNeeded = (HttpStatusCode.Conflict, "suggestion.choice_needed");
    protected static readonly (HttpStatusCode, string) SourceChanged = (HttpStatusCode.Conflict, "suggestion.source_changed");
    protected static readonly (HttpStatusCode, string) WorkExists = (HttpStatusCode.Conflict, "suggestion.work_exists");

    private Guid assetCategory;

    protected Person Planner { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Planner = await SignInAsync("plan", Role.Planner);
        assetCategory = (await Admin.PostAsync("asset-categories", new { code = "MACHINE", name = "Machines" })).Id;
    }

    protected async Task<Guid> AddAssetAsync(string code, string name, Guid? facility = null)
    {
        var created = await Admin.PostAsync("assets", new
        {
            code,
            name,
            categoryId = assetCategory,
            facilityId = facility ?? Organization.FacilityId,
            criticality = "Low",
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"asset: {created.Status} {created.Body}");
        return created.Id;
    }

    protected Task<Answer> TrySuggestAsync(
        OrganizationClient person, string text = Leak, Guid? category = null, Guid? asset = null, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(
            Suggestions,
            new
            {
                kind = "Text",
                language = "en",
                facilityId = Organization.FacilityId,
                categoryId = category ?? Category,
                assetId = asset,
                text,
            },
            key);
    }

    /// <summary>A suggestion from words that the planner typed.</summary>
    protected async Task<Guid> SuggestAsync(string text = Leak, Guid? category = null, Guid? asset = null) =>
        Made(await TrySuggestAsync(Planner.Client, text, category, asset)).Id;

    /// <summary>A suggestion from something that is stored already.</summary>
    protected Task<Answer> SuggestFromAsync(string kind, Guid source, OrganizationClient? person = null, string? text = null) =>
        (person ?? Planner.Client).PostAsync(Suggestions, new
        {
            kind,
            language = "en",
            facilityId = kind is "Finding" or "Measurement" ? (Guid?)null : Organization.FacilityId,
            categoryId = Category,
            sourceId = source,
            text,
        });

    protected static Answer Made(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        Assert.True(answer.Status == HttpStatusCode.Created, $"suggestion: {answer.Status} {answer.Body}");
        return answer;
    }

    protected Task<JsonElement> ReadAsync(Guid id, OrganizationClient? person = null) =>
        (person ?? Planner.Client).ReadAsync($"{Suggestions}/{id}");

    protected static JsonElement FieldOf(JsonElement suggestion, string name) =>
        suggestion.GetProperty("fields").EnumerateArray().Single(field => TextOf(field, "name") == name);

    protected static string? ValueOf(JsonElement suggestion, string name) => TextOf(FieldOf(suggestion, name), "value");

    /// <summary>All fields as they are shown, with these changes.</summary>
    protected static Dictionary<string, object?> Correction(
        JsonElement suggestion, params (string Field, object? Value)[] changes)
    {
        var body = suggestion.GetProperty("fields").EnumerateArray()
            .Where(field => TextOf(field, "name") is not (SuggestionFields.AssetLabel or SuggestionFields.Estimate))
            .ToDictionary(field => TextOf(field, "name")!, field => (object?)TextOf(field, "value"));
        body["estimateMinutes"] = ValueOf(suggestion, SuggestionFields.Estimate) is { } minutes
            ? int.Parse(minutes, System.Globalization.CultureInfo.InvariantCulture)
            : null;
        body["version"] = suggestion.GetProperty("version").GetInt32();
        body["isAssetDecided"] = false;
        return Changed(body, changes);
    }

    protected async Task<Answer> TryChangeAsync(
        Guid id, OrganizationClient person, params (string Field, object? Value)[] changes)
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PutAsync($"{Suggestions}/{id}", Correction(await ReadAsync(id), changes));
    }

    /// <summary>The planner corrects some fields and leaves the others as they are.</summary>
    protected async Task<JsonElement> ChangeAsync(Guid id, params (string Field, object? Value)[] changes)
    {
        var changed = await TryChangeAsync(id, Planner.Client, changes);
        Assert.True(changed.Status == HttpStatusCode.OK, $"change: {changed.Status} {changed.Body}");
        return changed.Body;
    }

    /// <summary>Adds what a plain text does not say and work needs.</summary>
    protected Task<JsonElement> CompleteAsync(Guid id) =>
        ChangeAsync(id, ("workTypeId", WorkType), ("priority", "High"));

    protected async Task<Answer> ApproveAsync(
        Guid id, OrganizationClient? person = null, object? assignment = null, object? start = null, object? proof = null,
        int? version = null, string? key = null) => await (person ?? Planner.Client).PostAsync(
            $"{Suggestions}/{id}/approve",
            new { version = version ?? await VersionOfAsync(id), assignment, start, proof },
            key);

    protected async Task<Answer> RejectAsync(Guid id, OrganizationClient? person = null) =>
        await (person ?? Planner.Client).PostAsync(
            $"{Suggestions}/{id}/reject", new { version = await VersionOfAsync(id), reason = "Nothing is wrong there." });

    /// <summary>The work that the approval made or led to.</summary>
    protected static Guid WorkOf(Answer approved)
    {
        ArgumentNullException.ThrowIfNull(approved);
        Assert.True(approved.Status == HttpStatusCode.OK, $"approval: {approved.Status} {approved.Body}");
        return approved.Body.GetProperty("decision").GetProperty("workOrder").GetProperty("id").GetGuid();
    }

    protected async Task<int> VersionOfAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.suggestions WHERE id = $1", id))!;

    protected async Task<Guid> WriteFindingAsync(string title = "The door sticks.", Guid? work = null)
    {
        var created = await Admin.PostAsync(Findings, new
        {
            title,
            severity = "Medium",
            locationId = work is null ? Organization.FacilityId : (Guid?)null,
            workOrderId = work,
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"finding: {created.Status} {created.Body}");
        return created.Id;
    }

    /// <summary>A photo that the planner took and that belongs to nothing yet.</summary>
    protected static async Task<Guid> UploadPhotoAsync(OrganizationClient person)
    {
        ArgumentNullException.ThrowIfNull(person);
        using var body = new ByteArrayContent(TestImages.Photo())
        {
            Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") },
        };
        var sent = await person.PostAsync("request-catalog/files?name=photo", body);
        Assert.True(sent.Status == HttpStatusCode.Created, $"photo: {sent.Status} {sent.Body}");
        return sent.Id;
    }

    /// <summary>What a server answers that is sure of everything it says.</summary>
    protected static DraftAnswer Drafted(params (string Name, string Value)[] fields) => new(
        [.. fields.Select(field => new DraftedField(field.Name, field.Value, 1))], []);

    /// <summary>Finished work on an asset, with what helped.</summary>
    protected async Task<Guid> SolvedAsync(Guid asset, string solution, Guid? facility = null, Guid? category = null)
    {
        var work = await SaveWorkAsync(
            ("assetId", asset), ("facilityId", facility ?? Organization.FacilityId), ("categoryId", category));
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Closed', solution = $2, closed_at = created_at WHERE id = $1", work, solution);
        return work;
    }
}
