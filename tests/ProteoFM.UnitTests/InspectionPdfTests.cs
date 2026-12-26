using System.Collections.Immutable;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;
using UglyToad.PdfPig;

namespace ProteoFM.UnitTests;

public sealed class InspectionPdfTests
{
    private static readonly DateTimeOffset HandedIn = new(2026, 7, 4, 21, 30, 0, TimeSpan.Zero);
    private static readonly Guid Pressure = new("00000300-0000-0000-0000-000000000001");
    private static readonly Guid Seal = new("00000300-0000-0000-0000-000000000002");
    private static readonly Guid Photo = new("00000300-0000-0000-0000-000000000003");
    private static readonly Guid Place = new("00000300-0000-0000-0000-000000000004");
    private static readonly Guid Hidden = new("00000300-0000-0000-0000-000000000005");
    private static readonly Guid Original = new("00000300-0000-0000-0000-000000000006");

    public static TheoryData<string> Locales => ["de", "en", "es", "fr", "tr"];

    [Theory]
    [MemberData(nameof(Locales))]
    public void EveryLanguageHasEveryWord(string locale)
    {
        var texts = InspectionPdfTexts.All[locale];

        Assert.Equal(Enum.GetValues<InspectionStatus>().Order(), texts.States.Keys.Order());
        Assert.Equal(Enum.GetValues<EvidenceCategory>().Order(), texts.Evidence.Keys.Order());
        Assert.Contains(texts.Title, Print(Sheet(InspectionStatus.HandedIn), locale), StringComparison.Ordinal);
    }

    [Fact]
    public void ItHasTheAnswersTheScoreAndTheNonconformities()
    {
        var text = Print(Sheet(InspectionStatus.HandedIn), "en");

        Assert.Contains("Weeklyround,version3", text, StringComparison.Ordinal);
        Assert.Contains("62.5%", text, StringComparison.Ordinal);
        Assert.Contains("Nonconforming", text, StringComparison.Ordinal);
        Assert.Contains("4.25bar", text, StringComparison.Ordinal);
        Assert.Contains("No·Failed·Critical", text, StringComparison.Ordinal);
        Assert.Contains("41.01,29.02(accurateto12m)", text, StringComparison.Ordinal);
        Assert.Contains("5July202600:30(Europe/Istanbul)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Hiddenquestion", text, StringComparison.Ordinal);
    }

    [Fact]
    public void OfAPhotoItNamesTheCopyThatIsShown()
    {
        var text = Print(Sheet(InspectionStatus.HandedIn), "en");

        Assert.Contains("Markedphoto", text, StringComparison.Ordinal);
        Assert.Contains("Thisisamarkedcopyofpump.jpg.", text, StringComparison.Ordinal);
        Assert.Contains("Leakatthevalve", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Originalphoto", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTimeOfThePrintStandsOnlyOnAnOpenOne()
    {
        var final = Sheet(InspectionStatus.HandedIn);
        var open = Sheet(InspectionStatus.Open);

        Assert.Equal(Print(final, "en"), Print(final, "en", HandedIn.AddDays(9)));
        Assert.Contains("Createdon", Print(open, "en"), StringComparison.Ordinal);
        Assert.Contains("Thisinspectionisnothandedin.", Print(open, "en"), StringComparison.Ordinal);
        Assert.DoesNotContain("Nonconformities", Print(open, "en"), StringComparison.Ordinal);
    }

    /// <returns>The letters without spaces, because the reader of the file guesses those.</returns>
    private static string Print(InspectionSheet sheet, string locale, DateTimeOffset? now = null)
    {
        using var document = PdfDocument.Open(InspectionPdf.Draw(sheet, locale, now ?? HandedIn));
        return string.Concat(document.GetPages().SelectMany(page => page.Letters).Select(letter => letter.Value))
            .Replace(" ", string.Empty, StringComparison.Ordinal);
    }

    internal static InspectionSheet Sheet(InspectionStatus status)
    {
        var isFinal = status == InspectionStatus.HandedIn;
        ImmutableArray<ProcedureField> fields =
        [
            new NumberField
            {
                Id = Pressure, Phase = ProcedurePhase.Work, Label = "Pressure", Unit = "bar", Precision = 2, Minimum = 0,
                Maximum = 10,
            },
            new YesNoField { Id = Seal, Phase = ProcedurePhase.Work, Label = "Is the seal dry?", IsCritical = true },
            new PhotoField
            {
                Id = Photo, Phase = ProcedurePhase.Work, Label = "The pump", ContentTypes = ["image/jpeg"],
                LargestBytes = 1000,
            },
            new PlaceField { Id = Place, Phase = ProcedurePhase.Work, Label = "Position" },
            new TextField { Id = Hidden, Phase = ProcedurePhase.Work, Label = "Hidden question" },
        ];
        ImmutableArray<ProcedureAnswer> answers =
        [
            new NumberAnswer(Pressure, 4.25m), new BooleanAnswer(Seal, false), new PlaceAnswer(Place, 41.01m, 29.02m, 12),
        ];
        var item = new InspectionItem(
            Guid.Empty, status, false, new BoundProcedure(Guid.Empty, 3, "Weekly round"), null, Guid.Empty, ["Tower"], null,
            null, null, "Europe/Istanbul", HandedIn.AddHours(-1), isFinal ? HandedIn : null, isFinal ? 62.5m : null,
            isFinal ? true : null, isFinal ? false : null, 1, null);
        return new InspectionSheet(
            new InspectionHeading("North campus", "Europe/Istanbul", ["Tower", "Hall"], "P-7 Pump", null),
            new ProcedureDefinition
            {
                Sections = [new ProcedureSection { Id = Guid.Empty, Title = "Pump room", Fields = fields }],
            },
            new InspectionDetails(
                Guid.Empty, 1, item, [.. answers.Select(answer => new InspectionAnswerItem(answer.FieldId, 1, answer, "Ada", HandedIn))],
                [Piece(Original, null, false, "pump.jpg", null), Piece(Guid.NewGuid(), Original, true, "marked.jpg", "Leak at the valve")],
                [.. fields.Select(field => new FieldState(field.Id, field.Phase, field.Id != Hidden, false, null))],
                new InspectionResult(62.5m, 5, 8, [Seal], [Seal], true), 4, "Ada", HandedIn, isFinal ? "Ada" : null, null,
                null, false, false, false));
    }

    private static InspectionEvidenceItem Piece(Guid id, Guid? originalId, bool isShown, string name, string? note) => new(
        id, Photo, 1, originalId is null ? EvidenceCategory.Photo : EvidenceCategory.MarkedPhoto, originalId, isShown,
        new FileItem(id, name, "image/jpeg", 900, false, "Ada", HandedIn, FileScanState.Clean), note, "Ada", HandedIn, null,
        null);
}
