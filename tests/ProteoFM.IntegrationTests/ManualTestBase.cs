using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization that keeps the manuals of its machines, and a machine of one model.</summary>
public abstract class ManualTestBase(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail)
{
    protected const string Manuals = "manuals";
    protected const string StepSuggestions = "manual-suggestions";
    protected const string Maker = "Pumpworks";
    protected const string Model = "PX-200";

    protected static readonly (HttpStatusCode, string) Withdrawn = (HttpStatusCode.Conflict, "manual.withdrawn");
    protected static readonly (HttpStatusCode, string) NotInForce = (HttpStatusCode.Conflict, "manual.not_in_force");

    private Guid machines;

    /// <summary>A day that is not today in any time zone.</summary>
    protected DateOnly Day(int fromToday) =>
        DateOnly.FromDateTime(Api.Clock.GetUtcNow().UtcDateTime).AddDays(fromToday);

    protected async Task<Guid> AddMachineAsync(
        string? maker = Maker, string? model = Model, Guid? facility = null)
    {
        if (machines == Guid.Empty)
        {
            machines = (await Admin.PostAsync("asset-categories", new { code = "PUMPS", name = "Pumps" })).Id;
        }

        var created = await Admin.PostAsync("assets", new
        {
            code = $"M-{Guid.NewGuid():N}"[..12],
            name = "Pump",
            categoryId = machines,
            facilityId = facility ?? Organization.FacilityId,
            criticality = "Low",
            brand = maker,
            model,
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"asset: {created.Status} {created.Body}");
        return created.Id;
    }

    protected Dictionary<string, object?> Manual(params (string Field, object? Value)[] changes) => Changed(
        new Dictionary<string, object?>
        {
            ["title"] = "Service manual",
            ["manufacturer"] = Maker,
            ["model"] = Model,
            ["edition"] = "1.0",
            ["startsOn"] = Day(-30),
            ["pageCount"] = 40,
        },
        changes);

    protected async Task<Guid> AddManualAsync(params (string Field, object? Value)[] changes)
    {
        var created = await Admin.PostAsync(Manuals, Manual(changes));
        Assert.True(created.Status == HttpStatusCode.Created, $"manual: {created.Status} {created.Body}");
        return created.Id;
    }

    protected static async Task<Answer> UploadManualAsync(
        OrganizationClient person, Guid manual, string contentType = "application/pdf", byte[]? content = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        using var body = new ByteArrayContent(content ?? TestImages.Pdf)
        {
            Headers = { ContentType = new MediaTypeHeaderValue(contentType) },
        };
        return await person.PostAsync($"{Manuals}/{manual}/files?name=manual.pdf", body);
    }

    /// <summary>A manual with a file in which the scan found nothing.</summary>
    protected async Task<Guid> AddReadyManualAsync(params (string Field, object? Value)[] changes)
    {
        var manual = await AddManualAsync(changes);
        var sent = await UploadManualAsync(Admin, manual);
        Assert.True(sent.Status == HttpStatusCode.Created, $"file: {sent.Status} {sent.Body}");
        await SetScanAsync("Clean");
        return manual;
    }

    protected async Task<Answer> TryReplaceAsync(
        Guid manual, string edition, int startsIn = -1, int? version = null, OrganizationClient? person = null) =>
        await (person ?? Admin).PostAsync($"{Manuals}/{manual}/editions", new
        {
            version = version ?? await ManualVersionAsync(manual),
            edition,
            startsOn = Day(startsIn),
        });

    protected async Task<Guid> ReplaceAsync(Guid manual, string edition, int startsIn = -1)
    {
        var made = await TryReplaceAsync(manual, edition, startsIn);
        Assert.True(made.Status == HttpStatusCode.Created, $"edition: {made.Status} {made.Body}");
        return made.Id;
    }

    protected async Task<Answer> TryWithdrawAsync(Guid manual, OrganizationClient? person = null, int? version = null) =>
        await (person ?? Admin).PostAsync(
            $"{Manuals}/{manual}/withdraw",
            new { version = version ?? await ManualVersionAsync(manual), reason = "The maker recalled it." });

    protected async Task WithdrawAsync(Guid manual)
    {
        var answer = await TryWithdrawAsync(manual);
        Assert.True(answer.Status == HttpStatusCode.OK, $"withdrawal: {answer.Status} {answer.Body}");
    }

    protected async Task<int> ManualVersionAsync(Guid manual) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.manuals WHERE id = $1", manual))!;

    /// <summary>The organization lets the server for drafts read manuals.</summary>
    protected Task<Answer> TurnStepsOnAsync() => TurnOnAsync(("suggestsSteps", true));

    protected static DraftAnswer Steps(params DraftedStep?[] steps) => new(null, null, steps);

    protected static DraftedStep Step(string label = "Check the seal", int? page = 3, string? quote = "Check the seal.") =>
        new(label, "Look below the pump.", page, quote);

    protected Task<Answer> TryAskAsync(Guid asset, OrganizationClient? person = null, Guid? manual = null) =>
        (person ?? Admin).PostAsync(StepSuggestions, new { assetId = asset, manualId = manual, language = "en" });

    /// <summary>Asks for steps and lets the worker bring the answer.</summary>
    protected async Task<JsonElement> AskAsync(Guid asset, OrganizationClient? person = null)
    {
        var asked = await TryAskAsync(asset, person);
        Assert.True(asked.Status == HttpStatusCode.Created, $"steps: {asked.Status} {asked.Body}");
        await DeliverAsync();
        return await Admin.ReadAsync($"{StepSuggestions}/{asked.Id}");
    }

    /// <summary>An answered suggestion for a machine, with the given steps.</summary>
    protected async Task<JsonElement> SuggestedAsync(params string[] labels)
    {
        await TurnStepsOnAsync();
        Drafter.Answer = _ => Steps([.. labels.Select((label, index) => Step(label, index + 1, $"{label}."))]);
        return await AskAsync(await AddMachineAsync());
    }

    /// <summary>Copies the steps into a new procedure, or into the draft of a known one.</summary>
    protected async Task<Answer> TryCopyAsync(
        JsonElement suggestion, Guid? procedure = null, OrganizationClient? person = null, params string[] labels) =>
        await (person ?? Admin).PostAsync($"{StepSuggestions}/{TextOf(suggestion, "id")}/copy", new
        {
            version = suggestion.GetProperty("version").GetInt32(),
            stepIds = suggestion.GetProperty("steps").EnumerateArray()
                .Where(step => labels.Length == 0 || labels.Contains(TextOf(step, "label")))
                .Select(step => step.GetProperty("id").GetGuid()).ToList(),
            procedureId = procedure,
            procedureVersion = procedure is { } known ? await DraftVersionAsync(known) : (int?)null,
            code = procedure is null ? $"P-{Guid.NewGuid():N}"[..12] : null,
            title = procedure is null ? "Care of the pump" : null,
        });

    protected async Task<Guid> CopyAsync(JsonElement suggestion, Guid? procedure = null)
    {
        var copied = await TryCopyAsync(suggestion, procedure);
        Assert.True(copied.Status == HttpStatusCode.OK, $"copy: {copied.Status} {copied.Body}");
        return copied.Body.GetProperty("procedureId").GetGuid();
    }

    protected async Task<int> DraftVersionAsync(Guid procedure) =>
        (await Admin.ReadAsync($"procedures/{procedure}")).GetProperty("version").GetInt32();

    protected async Task<Answer> TryPublishAsync(Guid procedure, OrganizationClient? person = null) =>
        await (person ?? Admin).PostAsync(
            $"procedures/{procedure}/publish", new { version = await DraftVersionAsync(procedure) });

    protected Task<JsonElement> SourcesAsync(Guid procedure) => Admin.ReadAsync($"procedures/{procedure}/manual-sources");

    /// <summary>Confirms the steps of the draft from these manuals, as they are now.</summary>
    protected async Task<Answer> TryReviewAsync(Guid procedure, OrganizationClient? person = null, params Guid[] manuals)
    {
        var looked = new List<object>();
        foreach (var manual in manuals)
        {
            looked.Add(new { id = manual, version = await ManualVersionAsync(manual) });
        }

        return await (person ?? Admin).PostAsync(
            $"procedures/{procedure}/manual-review", new { version = await DraftVersionAsync(procedure), manuals = looked });
    }

    protected static IReadOnlyList<Guid> IdsOf(JsonElement rows) =>
        [.. rows.EnumerateArray().Select(row => row.GetProperty("id").GetGuid())];

    /// <summary>Lets a person work at another site only.</summary>
    protected async Task MoveToOtherSiteAsync(Person person)
    {
        ArgumentNullException.ThrowIfNull(person);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $3 WHERE tenant_id = $1 AND membership_id = $2",
            Organization.Id, person.Member, await Admin.AddFacilityAsync("SITE-2"));
    }
}
