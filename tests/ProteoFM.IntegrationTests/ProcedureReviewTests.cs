using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A33: a step names a document and a video, and the person says that they looked at them.</summary>
public sealed class ProcedureReviewTests(DatabaseFixture database, StorageFixture storage)
    : MaterialTestBase(database, storage), IClassFixture<StorageFixture>
{
    private static readonly (HttpStatusCode, string) Invalid = (HttpStatusCode.BadRequest, "validation.failed");
    private static readonly (HttpStatusCode, string) Incomplete =
        (HttpStatusCode.UnprocessableEntity, "inspection.incomplete");

    private Guid document;
    private Guid video;

    [Fact]
    public async Task AnInspectionIsHandedInOnlyAfterThePersonLookedAtTheStep()
    {
        var inspection = await BeginAsync();

        var early = await HandInAsync(inspection);
        await ConfirmAsync(inspection, Buyer.Member);
        var withWordOfOther = await HandInAsync(inspection);
        await SucceedAsync(ConfirmAsync(inspection, document, video));

        Assert.Equal(Incomplete, early.Refusal);
        Assert.Equal("NotReviewed", Assert.Single(
            early.Body.GetProperty("errors").GetProperty(Seal.ToString()).EnumerateArray()).GetString());
        Assert.Equal(Incomplete, withWordOfOther.Refusal);
        await SucceedAsync(HandInAsync(inspection));
    }

    /// <summary>The files belong to the version that the work asks, so a newer version does not change what was seen.</summary>
    [Fact]
    public async Task TheConfirmationNamesTheDocumentAndTheVideoOfItsVersion()
    {
        var inspection = await BeginAsync();

        Assert.Equal(Invalid, (await ConfirmAsync(inspection, document, null)).Refusal);
        Assert.Equal(Invalid, (await ConfirmAsync(inspection, Guid.NewGuid(), video)).Refusal);
        await SucceedAsync(ConfirmAsync(inspection, document, video));
        await SucceedAsync(ConfirmAsync(inspection, document, video));

        var review = Assert.Single(RowsOf(await Technician.ReadAsync($"inspections/{inspection}"), "reviews"));
        Assert.Equal((Seal, document, video), (IdOf(review, "fieldId"), IdOf(review, "documentId"), IdOf(review, "videoId")));
        Assert.True(review.GetProperty("isMine").GetBoolean());
        Assert.False(Assert.Single(RowsOf(await Admin.ReadAsync($"inspections/{inspection}"), "reviews"))
            .GetProperty("isMine").GetBoolean());
        Assert.Equal(1, await CountAsync("inspection_reviews"));
    }

    [Fact]
    public async Task LookingAtAVideoGivesNoQualification()
    {
        var inspection = await BeginAsync();
        await SucceedAsync(ConfirmAsync(inspection, document, video));
        await SucceedAsync(HandInAsync(inspection));

        Assert.Equal((0, 0), (await CountAsync("qualifications"), await CountAsync("skills")));
        Assert.Equal((0, 0), (await CountAsync("certificates"), await CountAsync("certificate_versions")));
    }

    [Fact]
    public async Task AfterTheHandInNothingIsConfirmed()
    {
        var inspection = await BeginAsync();
        await SucceedAsync(ConfirmAsync(inspection, document, video));
        await SucceedAsync(HandInAsync(inspection));

        var late = await ConfirmAsync(inspection, document, video);

        Assert.Equal((HttpStatusCode.Conflict, "inspection.wrong_status"), late.Refusal);
    }

    /// <summary>The open inspection of started work, with its only question answered.</summary>
    private async Task<Guid> BeginAsync()
    {
        var procedure = await AddProcedureAsync();
        document = (await SucceedAsync(
            UploadAsync(Admin, $"procedures/{procedure}/files", "manual.pdf"), HttpStatusCode.Created)).Id;
        using var film = new ByteArrayContent(TestImages.Film())
        {
            Headers = { ContentType = new MediaTypeHeaderValue("video/mp4") },
        };
        video = (await SucceedAsync(
            Admin.PostAsync($"procedures/{procedure}/files?name=manual.mp4", film), HttpStatusCode.Created)).Id;
        await Organization.PassFilesAsync();
        await PublishProcedureAsync(procedure, new
        {
            type = "yesNo",
            id = Seal,
            phase = "Work",
            label = "Is it dry?",
            isRequired = true,
            documentId = document,
            videoId = video,
            mustReview = true,
        });
        var work = await AddWorkAsync(await AddTemplateAsync("Pump", procedure: procedure));
        await SucceedAsync(StartAsync(work));
        var inspection = (await SucceedAsync(
            Technician.PostAsync("inspections", new { workOrderId = work }), HttpStatusCode.Created)).Id;
        await SucceedAsync(Technician.PutAsync(
            $"inspections/{inspection}/answers/{Seal}",
            new { version = 0, answer = new { type = "boolean", fieldId = Seal, value = true } }));
        return inspection;
    }

    private Task<Answer> ConfirmAsync(Guid inspection, Guid? seenDocument, Guid? seenVideo) => Technician.PutAsync(
        $"inspections/{inspection}/reviews/{Seal}", new { documentId = seenDocument, videoId = seenVideo });

    /// <summary>Another person said it before, which counts for nobody else.</summary>
    private Task<object?> ConfirmAsync(Guid inspection, Guid person) => Organization.ExecuteAsync(
        """
        INSERT INTO org.inspection_reviews (tenant_id, inspection_id, field_id, reviewed_by, document_id, video_id, reviewed_at)
        VALUES ($1, $2, $3, $4, $5, $6, now())
        """,
        Organization.Id, inspection, Seal, person, document, video);

    private async Task<Answer> HandInAsync(Guid inspection) => await Technician.PostAsync(
        $"inspections/{inspection}/submit", new { version = await VersionOfAsync("inspections", inspection) });
}
