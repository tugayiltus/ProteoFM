using System.Net;
using System.Net.Http.Headers;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Conditions that a file of the person meets.</summary>
public sealed class FieldRuleEvidenceTests(DatabaseFixture database, StorageFixture storage)
    : FieldRuleTestBase(database), IClassFixture<StorageFixture>
{
    private const string Picture = "image/jpeg";

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Fact]
    public async Task EvidenceAndSoundAreDifferentConditions()
    {
        await RuleAsync(Condition(First, "HandIn", "Evidence"), Condition(Second, "HandIn", "SoundRecording"));
        var work = await StartedAsync();

        Assert.Equal("field_rule.sound_required", RefusalFor(await HandInAsync(work), Second));
        await UploadAsync(Admin, work, Picture, TestImages.Photo());
        Assert.Equal(Unmet("evidence_required"), (await HandInAsync(work)).Refusal);
        await UploadAsync(Technician.Client, work, "audio/ogg", TestImages.Sound);
        Assert.Equal(Unmet("evidence_required"), (await HandInAsync(work)).Refusal);
        await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Fact]
    public async Task TheSignatureOfTheReportingPersonIsAPictureOfThisWork()
    {
        await RuleAsync(Condition(First, "HandIn", "ReporterSignature"));
        var work = await StartedAsync();
        var other = await GivenWorkAsync();
        var foreign = await UploadAsync(Technician.Client, other, Picture, TestImages.Photo());
        var document = await UploadAsync(Technician.Client, work, "application/pdf", TestImages.Pdf);
        var signature = await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());

        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"), (await ProveAsync(Technician.Client, work, First)).Refusal);
        foreach (var wrong in new[] { foreign, document, Guid.NewGuid() })
        {
            Assert.Equal(WrongTarget, (await ProveAsync(Technician.Client, work, First, new { fileId = wrong })).Refusal);
        }

        Assert.Equal(Unmet("signature_required"), (await HandInAsync(work)).Refusal);
        Assert.Equal(
            HttpStatusCode.OK, (await ProveAsync(Technician.Client, work, First, new { fileId = signature })).Status);
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Fact]
    public async Task ASignatureIsNoEvidence()
    {
        await RuleAsync(Condition(First, "HandIn", "Evidence"), Condition(Second, "HandIn", "ReporterSignature"));
        var work = await StartedAsync();
        var signature = await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());
        Assert.Equal(
            HttpStatusCode.OK, (await ProveAsync(Technician.Client, work, Second, new { fileId = signature })).Status);

        Assert.Equal(Unmet("evidence_required"), (await HandInAsync(work)).Refusal);

        await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Fact]
    public async Task ASignatureIsNotThePhotoOfTheCategory()
    {
        var category = await Admin.PostAsync(
            "request-categories", new { name = "Damage", priority = "High", requiresPhoto = true });
        await RuleAsync(Condition(First, "HandIn", "ReporterSignature"));
        var work = await SaveWorkAsync(
            ("categoryId", category.Id), ("assignment", new { assigneeId = Technician.Member }));
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        var signature = await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());
        Assert.Equal(
            HttpStatusCode.OK, (await ProveAsync(Technician.Client, work, First, new { fileId = signature })).Status);

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "work_order.photo_required"), (await HandInAsync(work)).Refusal);

        await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OneFileIsNotTheLivePictureAndTheSignature(bool signsFirst)
    {
        await RuleAsync(Condition(First, "HandIn", "LivePicture"), Condition(Second, "HandIn", "ReporterSignature"));
        var work = await StartedAsync();
        var file = await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());
        var (one, two) = signsFirst ? (Second, First) : (First, Second);

        var first = await ProveAsync(Technician.Client, work, one, ProofOf(one, file));
        var again = await ProveAsync(Technician.Client, work, two, ProofOf(two, file));

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal(WrongTarget, again.Refusal);
        var another = await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());
        Assert.Equal(HttpStatusCode.OK, (await ProveAsync(Technician.Client, work, two, ProofOf(two, another))).Status);
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);

        static object ProofOf(Guid condition, Guid file) =>
            condition == First ? new { fileId = file, origin = "Camera" } : new { fileId = file };
    }

    [Fact]
    public async Task AFileThatTheCheckRefusedDoesNotCount()
    {
        await RuleAsync(Condition(First, "HandIn", "Evidence"));
        var work = await StartedAsync();
        var file = await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());

        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Refused', action_due_at = now() + interval '1 day', scanned_at = now() "
            + "WHERE tenant_id = $1 AND id = $2",
            Organization.Id, file);

        Assert.Equal(Unmet("evidence_required"), (await HandInAsync(work)).Refusal);
    }

    [Fact]
    public async Task OnlyAPictureFromTheCameraIsALivePictureAndItsSourceIsNotProven()
    {
        await RuleAsync(Condition(First, "HandIn", "LivePicture"));
        var work = await StartedAsync();
        var file = await UploadAsync(Technician.Client, work, Picture, TestImages.Photo());

        // The picture alone is evidence, but nobody said that it is live.
        Assert.Equal(Unmet("live_picture_required"), (await HandInAsync(work)).Refusal);
        var picked = await ProveAsync(Technician.Client, work, First, new { fileId = file, origin = "Gallery" });
        var refused = await ProveAsync(Technician.Client, work, First, new { origin = "PermissionRefused" });
        var silent = await ProveAsync(Technician.Client, work, First, new { fileId = file });
        Assert.Equal(Unmet("live_picture_required"), picked.Refusal);
        Assert.Equal(Unmet("live_picture_required"), refused.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), silent.Refusal);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.field_proofs WHERE work_order_id = $1", work));
        Assert.Equal(Unmet("live_picture_required"), (await HandInAsync(work)).Refusal);

        var taken = await ProveAsync(Technician.Client, work, First, new { fileId = file, origin = "Camera" });

        Assert.Equal(HttpStatusCode.OK, taken.Status);
        Assert.Equal("NotProven", TextOf(taken.Body.EnumerateArray().Single(), "source"));
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    private async Task<Guid> StartedAsync()
    {
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        return work;
    }

    private static async Task<Guid> UploadAsync(OrganizationClient person, Guid work, string type, byte[] content)
    {
        using var body = new ByteArrayContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue(type);
        var sent = await person.PostAsync($"work-orders/{work}/files?name=evidence", body);
        Assert.True(sent.Status == HttpStatusCode.Created, $"file: {sent.Status} {sent.Body}");
        return sent.Id;
    }
}
