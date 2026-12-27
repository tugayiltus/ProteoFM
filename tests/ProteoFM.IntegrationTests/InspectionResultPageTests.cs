using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ProteoFM.IntegrationTests;

/// <summary>The page with everything about one inspection.</summary>
public sealed class InspectionResultPageTests(DatabaseFixture database) : FindingTestBase(database)
{
    private static readonly Guid Remarks = new("00000200-0000-0000-0000-000000000011");

    [Fact]
    public async Task CompletionScoreAndCriticalFailureStandApart()
    {
        var id = await OwnAsync(await PublishedWithAsync(
            Weighed(Seal, "Is the seal dry?", weight: 1, isCritical: true), Weighed(Noise, "Is it quiet?", weight: 9),
            new { type = "text", id = Remarks, phase = "Work", label = "Remarks" }));
        await AnswerAsync(id, YesNo(Seal, false), Seal);
        await AnswerAsync(id, YesNo(Noise, true), Noise);
        Api.Clock.Advance(TimeSpan.FromMinutes(7));
        Done(await StepAsync(Technician.Client, id, "submit"));

        var page = await ResultAsync(Technician.Client, id);

        var completion = page.GetProperty("summary").GetProperty("completion");
        Assert.Equal(2, completion.GetProperty("answered").GetInt32());
        Assert.Equal(3, completion.GetProperty("applicable").GetInt32());
        Assert.Equal(67, completion.GetProperty("percent").GetInt32());
        Assert.Equal(90m, page.GetProperty("conformityScore").GetDecimal());
        Assert.True(page.GetProperty("hasCriticalFailure").GetBoolean());
        Assert.Equal(7, page.GetProperty("durationMinutes").GetInt32());
        Assert.Equal("inspection.no_safety_decision", TextOf(page, "notice"));
        var open = Assert.Single(page.GetProperty("summary").GetProperty("unanswered").EnumerateArray());
        Assert.Equal(("Remarks", "LeftEmpty"), (TextOf(open, "label"), TextOf(open, "reason")));
    }

    [Fact]
    public async Task ARequiredGapIsNamedAndRefusesTheHandIn()
    {
        var id = await OwnAsync(await TwoQuestionsAsync());
        await AnswerAsync(id, YesNo(Noise, true), Noise);

        var refused = await StepAsync(Technician.Client, id, "submit");
        var page = await ResultAsync(Technician.Client, id);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "inspection.incomplete"), refused.Refusal);
        var open = Assert.Single(page.GetProperty("summary").GetProperty("unanswered").EnumerateArray());
        Assert.Equal(("Is the seal dry?", "Required"), (TextOf(open, "label"), TextOf(open, "reason")));
        Assert.Equal(JsonValueKind.Null, page.GetProperty("durationMinutes").ValueKind);
    }

    /// <summary>The labels of the answers and the print come from the version that was filled.</summary>
    [Fact]
    public async Task ANewVersionChangesNoOldResult()
    {
        var procedure = await TwoQuestionsAsync();
        var id = await OwnAsync(procedure);
        await HandInAsync(id, isDry: true);
        var before = await ResultAsync(Admin, id);
        var printed = await PrintAsync(id);

        await PublishFieldsAsync(
            procedure,
            new { type = "yesNo", id = Seal, phase = "Work", label = "A new question", isRequired = true, weight = 5 },
            new { type = "text", id = Remarks, phase = "Work", label = "A further question", isRequired = true });

        Assert.Equal(before.GetRawText(), (await ResultAsync(Admin, id)).GetRawText());
        Assert.Equal(printed, await PrintAsync(id));
        Assert.Contains("Is the seal dry?", printed, StringComparison.Ordinal);
        var asked = await Admin.ReadAsync($"{Inspections}/{id}/procedure");
        Assert.Contains("Is the seal dry?", asked.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("A new question", asked.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFindingsComeWithTheirPersonAndTheirCorrection()
    {
        var (inspection, finding) = await CorrectedFindingAsync();

        var page = await ResultAsync(Admin, inspection);

        var found = Assert.Single(page.GetProperty("findings").EnumerateArray());
        Assert.Equal(finding, found.GetProperty("item").GetProperty("id").GetGuid());
        Assert.Equal(Technician.Member, found.GetProperty("item").GetProperty("responsibleId").GetGuid());
        Assert.Equal("New seal.", TextOf(Assert.Single(found.GetProperty("corrections").EnumerateArray()), "correction"));
    }

    [Fact]
    public async Task OnlyAReaderOfTheInspectionReadsTheResult()
    {
        var id = await OwnAsync(await TwoQuestionsAsync());
        var other = await SignInAsync("other", Role.Technician);
        var requester = await SignInAsync("asks", Role.Requester);

        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"{Inspections}/{id}/result")).Status);
        Assert.Equal(Forbidden, (await requester.Client.GetAsync($"{Inspections}/{id}/result")).Refusal);
    }

    private static object Weighed(Guid id, string label, int weight, bool isCritical = false) => new
    {
        type = "yesNo",
        id,
        phase = "Work",
        label,
        isRequired = true,
        weight,
        isCritical,
    };

    private static Task<JsonElement> ResultAsync(OrganizationClient person, Guid id) =>
        person.ReadAsync($"{Inspections}/{id}/result");

    private async Task<string> PrintAsync(Guid id)
    {
        using var document = PdfDocument.Open(await Admin.ReadBytesAsync($"{Inspections}/{id}/pdf?language=en"));
        var text = string.Join(' ', document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
