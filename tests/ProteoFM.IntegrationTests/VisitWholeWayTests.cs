using System.Net;
using System.Net.Http.Headers;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// From the call to the end of the visit. The photo, the service form and the signature are the files and the procedure of
/// the work (ADR-0027, ADR-0042), so a visit needs no evidence of its own.
/// </summary>
public sealed class VisitWholeWayTests(DatabaseFixture database, StorageFixture storage)
    : FieldServiceTestBase(database), IClassFixture<StorageFixture>
{
    private const string Jpeg = "image/jpeg";
    private static readonly Guid Dry = new("00000200-0000-0000-0000-000000000001");
    private static readonly Guid Signature = new("00000200-0000-0000-0000-000000000004");

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task TheTechnicianOfAVisitReachesThePhotoTheFormAndTheSignature()
    {
        await AddDayShiftAsync(Member);
        var procedure = await PublishFormAsync();
        var call = await Planner.PostAsync("service-calls", new
        {
            work = new
            {
                facilityId = Organization.FacilityId,
                categoryId = Category,
                workTypeId = WorkType,
                priority = "High",
                title = "Pump leaks",
                description = "Water below the pump.",
                estimateMinutes = Length,
                procedure = new { procedureId = procedure, number = 1 },
            },
            channel = "Phone",
            callerName = Caller,
        });
        Assert.True(call.Status == HttpStatusCode.Created, $"call: {call.Status} {call.Body}");
        var work = IdOf(call.Body.GetProperty("work"));

        var visit = await ArriveAsync(await PlanVisitAsync(work), PositionNow());
        await ActAsync(Technician, work, "start");
        var photo = await SendPhotoAsync($"work-orders/{work}/files?name=pump");
        Assert.True(photo.Status == HttpStatusCode.Created, $"photo: {photo.Status} {photo.Body}");
        await FillAndSignAsync(work);
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New seal." });
        var finished = await FinishAsync(visit, note: "Seal changed.");

        Assert.Equal("Finished", TextOf(finished.Body, "state"));
        Assert.Equal("PendingReview", TextOf(await ReadWorkAsync(work), "status"));
        Assert.Equal(0, await CountAsync("org.bookings", "released_at IS NULL"));
        Assert.Equal(1, await CountAsync("org.files", $"work_order_id = '{work}'"));
        Assert.Equal(1, await CountAsync("org.inspection_evidence", "signed_at IS NOT NULL"));
    }

    private async Task<Guid> PublishFormAsync()
    {
        var created = await Planner.PostAsync("procedures", new { code = "FORM", title = "Service form" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var path = $"procedures/{created.Id}";
        object[] fields =
        [
            new { type = "yesNo", id = Dry, phase = "Work", label = "Is the seal dry?", isRequired = true },
            new
            {
                type = "signature",
                id = Signature,
                phase = "HandOver",
                label = "Signature of the customer",
                isRequired = true,
                contentTypes = new[] { Jpeg },
                largestBytes = 5_000_000,
            },
        ];
        var saved = await Planner.PutAsync($"{path}/draft", new
        {
            version = await VersionAsync(),
            definition = new
            {
                sections = new[] { new { id = new Guid("00000200-0000-0000-0000-000000000009"), title = "Pump", fields } },
            },
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await Planner.PostAsync($"{path}/publish", new { version = await VersionAsync() });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
        return created.Id;

        async Task<int> VersionAsync() => (await Planner.ReadAsync(path)).GetProperty("version").GetInt32();
    }

    private async Task FillAndSignAsync(Guid work)
    {
        var form = await Technician.PostAsync("inspections", new { workOrderId = work });
        Assert.True(form.Status == HttpStatusCode.Created, $"form: {form.Status} {form.Body}");
        var path = $"inspections/{form.Id}";
        var answered = await Technician.PutAsync(
            $"{path}/answers/{Dry}", new { version = 0, answer = new { type = "boolean", fieldId = Dry, value = true } });
        Assert.True(answered.Status == HttpStatusCode.OK, $"answer: {answered.Status} {answered.Body}");
        var sent = await SendPhotoAsync($"{path}/evidence?field={Signature}&name=signature.jpg");
        Assert.True(sent.Status == HttpStatusCode.OK, $"signature: {sent.Status} {sent.Body}");
        var piece = IdOf(Assert.Single(sent.Body.GetProperty("evidence").EnumerateArray()));
        var signed = await Technician.PostAsync(
            $"{path}/evidence/{piece}/sign",
            new { answersVersion = 1, role = "Customer", declaration = "The pump works again." });
        Assert.True(signed.Status == HttpStatusCode.OK, $"sign: {signed.Status} {signed.Body}");
        await Organization.PassFilesAsync();
        var present = await Technician.ReadAsync(path);
        var handedIn = await Technician.PostAsync(
            $"{path}/submit", new { version = present.GetProperty("version").GetInt32() });
        Assert.True(handedIn.Status == HttpStatusCode.OK, $"hand-in: {handedIn.Status} {handedIn.Body}");
    }

    private async Task<Answer> SendPhotoAsync(string address)
    {
        using var body = new ByteArrayContent(TestImages.Photo());
        body.Headers.ContentType = new MediaTypeHeaderValue(Jpeg);
        return await Technician.PostAsync(address, body);
    }
}
