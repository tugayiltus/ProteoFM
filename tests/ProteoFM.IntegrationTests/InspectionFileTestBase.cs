using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds a file storage and helpers to send evidence.</summary>
public abstract class InspectionFileTestBase(DatabaseFixture database, StorageFixture storage) : InspectionTestBase(database)
{
    protected const string Jpeg = "image/jpeg";
    protected const long LargestPhoto = 5_000_000;

    /// <summary>The further questions of the procedures in these tests.</summary>
    protected static readonly Guid Photo = new("00000200-0000-0000-0000-000000000003");
    protected static readonly Guid Signature = new("00000200-0000-0000-0000-000000000004");
    protected static readonly (HttpStatusCode, string) Incomplete =
        (HttpStatusCode.UnprocessableEntity, "inspection.incomplete");

    protected static readonly (HttpStatusCode, string) NotClean =
        (HttpStatusCode.Conflict, "inspection.evidence_not_clean");

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    /// <summary>A question that is critical, counts, and wants a photo when it fails.</summary>
    protected static object FilterField() => new
    {
        type = "yesNo",
        id = Seal,
        phase = "Work",
        label = "Is the filter clean?",
        isRequired = true,
        weight = 3,
        isCritical = true,
        needsPhotoOnFailure = true,
    };

    protected static object MediaField(string type, Guid id, bool isRequired = false) => new
    {
        type,
        id,
        phase = "HandOver",
        label = "At the pump",
        isRequired,
        contentTypes = new[] { Jpeg },
        largestBytes = LargestPhoto,
    };

    protected static async Task<Answer> SendAsync(
        OrganizationClient person, Guid inspection, Guid field, byte[] content, string? key = null, Guid? original = null,
        string contentType = Jpeg)
    {
        ArgumentNullException.ThrowIfNull(person);
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var address = $"{Inspections}/{inspection}/evidence?field={field}&name=pump.jpg";
        return await person.PostAsync(original is null ? address : $"{address}&originalId={original}", body, key);
    }

    /// <summary>Sends a photo that is taken.</summary>
    /// <returns>The piece of evidence.</returns>
    protected async Task<JsonElement> AddAsync(Guid inspection, Guid field, Guid? original = null)
    {
        var sent = await SendAsync(Technician.Client, inspection, field, TestImages.Photo(), original: original);
        Assert.True(sent.Status == HttpStatusCode.OK, $"evidence: {sent.Status} {sent.Body}");
        return EvidenceOf(sent.Body)[^1];
    }

    protected static Task<Answer> SignAsync(OrganizationClient person, Guid inspection, Guid piece, int answersVersion)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(
            $"{Inspections}/{inspection}/evidence/{piece}/sign",
            new { answersVersion, role = "Caretaker", declaration = "I have seen the pump." });
    }

    /// <summary>What the scan does when it finds something harmful.</summary>
    protected async Task RefuseFileAsync(JsonElement piece) => await Organization.ExecuteAsync(
        "UPDATE org.files SET scan_state = 'Refused', action_due_at = now() + interval '1 day', scanned_at = now() "
        + "WHERE tenant_id = $1 AND id = $2",
        Organization.Id, IdOf(piece.GetProperty("file")));

    /// <summary>What a refusal says about a field.</summary>
    protected static string? FaultOf(Answer refused, Guid field)
    {
        ArgumentNullException.ThrowIfNull(refused);
        return refused.Body.GetProperty("errors").GetProperty(field.ToString()).EnumerateArray().Single().GetString();
    }

    protected static IReadOnlyList<JsonElement> EvidenceOf(JsonElement inspection) =>
        [.. inspection.GetProperty("evidence").EnumerateArray()];

    protected static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    protected async Task<JsonElement> ReadInspectionAsync(Guid id) =>
        await Technician.Client.ReadAsync($"{Inspections}/{id}");
}
