using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>People who speak a request into their phone.</summary>
public abstract class RecordingTestBase(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : AssistanceTestBase(database, mail)
{
    protected const string Transcripts = "transcripts";
    protected const string Heard = "Water is leaking under the sink";

    protected static readonly (HttpStatusCode, string) Confirmed = (HttpStatusCode.Conflict, "transcript.confirmed");
    protected static readonly (HttpStatusCode, string) OldVersion = (HttpStatusCode.Conflict, "version.conflict");

    protected StorageFixture Storage { get; } = storage;

    protected Guid Category { get; private set; }

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings.Concat(Storage.Settings));

    protected override IReadOnlyDictionary<string, string?> WorkerSettings => Storage.Settings;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Category = await AddCategoryAsync();
    }

    protected async Task<Guid> AddCategoryAsync()
    {
        var added = await Admin.PostAsync("request-categories", new { name = $"Water {Guid.NewGuid():N}", priority = "High" });
        Assert.Equal(HttpStatusCode.Created, added.Status);
        return added.Id;
    }

    protected Task<Answer> SpeakAsync(OrganizationClient person, string? key = null) =>
        SpeakAsync(person, $"&language=en&categoryId={Category}", "audio/ogg", TestImages.Sound, key);

    protected static async Task<Answer> SpeakAsync(
        OrganizationClient person, string query, string contentType, byte[] content, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        using var body = new ByteArrayContent(content)
        {
            Headers = { ContentType = new MediaTypeHeaderValue(contentType) },
        };
        return await person.PostAsync($"{Transcripts}?name=voice{query}", body, key);
    }

    /// <summary>Speaks, and the virus scan finds nothing.</summary>
    protected async Task<Guid> SpokenAsync(OrganizationClient person)
    {
        var made = await SpeakAsync(person);
        Assert.True(made.Status == HttpStatusCode.Created, $"recording: {made.Status} {made.Body}");
        await SetScanAsync("Clean");
        return made.Id;
    }

    protected async Task SetScanAsync(string state) => await Organization.ExecuteAsync(
        "UPDATE org.files SET scan_state = $2, action_due_at = CASE WHEN $2 NOT IN ('Clean', 'Uncheckable') THEN now() END "
        + "WHERE tenant_id = $1 AND scan_state = 'Waiting'",
        Organization.Id, state);

    protected static Task<JsonElement> TranscriptAsync(OrganizationClient person, Guid id)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.ReadAsync($"{Transcripts}/{id}");
    }

    protected static async Task<Answer> CorrectAsync(OrganizationClient person, Guid id, string text)
    {
        ArgumentNullException.ThrowIfNull(person);
        var version = (await TranscriptAsync(person, id)).GetProperty("version").GetInt32();
        return await person.PutAsync($"{Transcripts}/{id}", new { text, version });
    }

    protected Task<Answer> ConfirmAsync(
        OrganizationClient person, Guid id, int version, string description = "Water leaks under the sink of the kitchen.",
        string? key = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(
            $"{Transcripts}/{id}/confirm",
            new
            {
                version,
                request = new
                {
                    facilityId = Organization.FacilityId,
                    categoryId = Category,
                    title = "Leak in the kitchen",
                    description,
                },
            },
            key);
    }

    protected async Task<long> CountAsync(string table) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM {table} WHERE tenant_id = $1", Organization.Id))!;
}
