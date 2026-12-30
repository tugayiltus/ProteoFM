using System.Text.Json.Nodes;
using ProteoFM.Modules.Compliance;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;
using UglyToad.PdfPig;

namespace ProteoFM.UnitTests;

public sealed class CompliancePdfTests
{
    private static readonly string[] Certificates = ["certifica", "zertifi", "sertifika"];
    private static readonly DateTimeOffset Approved = new(2026, 7, 4, 21, 30, 0, TimeSpan.Zero);
    private static readonly Guid Work = new("00000400-0000-0000-0000-000000000001");
    private static readonly Guid Earlier = new("00000400-0000-0000-0000-000000000002");
    private static readonly Guid First = new("00000400-0000-0000-0000-000000000003");
    private static readonly Guid Second = new("00000400-0000-0000-0000-000000000004");

    public static TheoryData<string> Locales => ["de", "en", "es", "fr", "tr"];

    [Theory]
    [MemberData(nameof(Locales))]
    public void EveryLanguageHasEveryWord(string locale)
    {
        var texts = CompliancePdfTexts.All[locale];

        Assert.Equal(Enum.GetValues<FindingSeverity>().Order(), texts.Severities.Keys.Order());
        Assert.Equal(Enum.GetValues<FindingState>().Order(), texts.States.Keys.Order());
        Assert.Equal(Enum.GetValues<VerificationOutcome>().Order(), texts.Outcomes.Keys.Order());
        Assert.All(
            [texts.Title, texts.WorkOrder, texts.Inspection, texts.Files, texts.Findings, texts.NoFindings, texts.Unknown],
            text => Assert.False(string.IsNullOrWhiteSpace(text)));
        Assert.All(
            [
                .. typeof(CompliancePdfFields).GetProperties().Where(property => property.PropertyType == typeof(string))
                    .Select(property => property.GetValue(texts.Fields)),
                .. typeof(CompliancePdfFinding).GetProperties().Where(property => property.PropertyType == typeof(string))
                    .Select(property => property.GetValue(texts.Finding)),
            ],
            text => Assert.False(string.IsNullOrWhiteSpace((string?)text)));
    }

    [Theory]
    [MemberData(nameof(Locales))]
    public void EveryLanguageSaysThatItIsNoCertificate(string locale)
    {
        var texts = CompliancePdfTexts.All[locale];

        Assert.Contains(Squeeze(texts.Notice), Print(Snapshot() with { Locale = locale }), StringComparison.Ordinal);
        Assert.All(
            [texts.Title, texts.WorkOrder, texts.Inspection],
            text => Assert.DoesNotContain(
                Certificates, word => text.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void ItHasTheWorkItsFilesItsFormAndTheRecordBefore()
    {
        var text = Print(Snapshot());

        Assert.Contains("Recordofclosedmaintenancework", text, StringComparison.Ordinal);
        Assert.Contains($"Workorder{Work}", text, StringComparison.Ordinal);
        Assert.Contains($"Followsrecord{Earlier}", text, StringComparison.Ordinal);
        Assert.Contains("ClosedbyAda", text, StringComparison.Ordinal);
        Assert.Contains("Newseal.", text, StringComparison.Ordinal);
        Assert.Contains("invoice.pdf", text, StringComparison.Ordinal);
        Assert.Contains("Weeklyround,version3", text, StringComparison.Ordinal);
        Assert.Contains("62.5%", text, StringComparison.Ordinal);
        Assert.Contains("5July202600:30(Europe/Istanbul)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOpenFindingIsShownWithItsHistory()
    {
        var text = Print(Snapshot());

        Assert.Contains("Atthistime1ofthesefindingswerenotclosed.", text, StringComparison.Ordinal);
        Assert.Contains("ResponsibleGrace", text, StringComparison.Ordinal);
        Assert.Contains("Due", text, StringComparison.Ordinal);
        Assert.Contains("Thesealwasold.", text, StringComparison.Ordinal);
        Assert.Contains("Failed·Itstillleaks.", text, StringComparison.Ordinal);
        Assert.Contains("Unknownperson,5July202600:30(Europe/Istanbul)", text, StringComparison.Ordinal);

        // The first correction stands before the second one, and the decision about it in between.
        Assert.Matches("Oldglue\\..*Itstillleaks\\..*Newring\\.", text);
    }

    [Fact]
    public void WithoutAFindingItSaysSo()
    {
        var text = Print(Snapshot() with { Findings = [] });

        Assert.Contains("Nofinding.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Atthistime", text, StringComparison.Ordinal);
    }

    /// <summary>The database gives the properties back in an order of its own.</summary>
    [Fact]
    public void WhatWasWrittenDownDrawsTheSameLater()
    {
        var snapshot = Snapshot();

        var read = ComplianceSnapshot.Read(Sort(snapshot.Write()));

        Assert.Equal(snapshot.Write(), read.Write());
        Assert.Equal(Print(snapshot), Print(read));
    }

    /// <returns>The letters without spaces, because the reader of the file guesses those.</returns>
    private static string Print(ComplianceSnapshot snapshot)
    {
        using var document = PdfDocument.Open(CompliancePdf.Draw(snapshot));
        return Squeeze(string.Concat(
            document.GetPages().SelectMany(page => page.Letters).Select(letter => letter.Value)));
    }

    private static string Squeeze(string text) => string.Concat(text.Where(letter => !char.IsWhiteSpace(letter)));

    /// <summary>Sorts the properties by length and then by letter, as `jsonb` does.</summary>
    private static string Sort(string json)
    {
        return Order(JsonNode.Parse(json))!.ToJsonString();

        static JsonNode? Order(JsonNode? node) => node switch
        {
            JsonObject row => new JsonObject(
                row.OrderBy(property => property.Key.Length).ThenBy(property => property.Key, StringComparer.Ordinal)
                    .Select(property => KeyValuePair.Create(property.Key, Order(property.Value)))),
            JsonArray list => new JsonArray([.. list.Select(Order)]),
            _ => node?.DeepClone(),
        };
    }

    private static ComplianceSnapshot Snapshot()
    {
        var sheet = InspectionPdfTests.Sheet(InspectionStatus.HandedIn);
        Assert.True(ProcedureJson.TryWrite(sheet.Procedure, out var procedure, out _));
        var work = new WorkOrderSheet(
            "North campus", "WO-2026-0007", "Pump leaks", WorkOrderStatus.Closed, WorkPriority.High, "corrective", null, null,
            ["Tower"], "P-7 Pump", "Grace", null, null, "Ada", Approved.AddDays(-1), Approved.AddHours(-1), Approved, null,
            "Water below the pump.", "New seal.", null, "Europe/Istanbul");
        return new ComplianceSnapshot(
            "North campus", "en", "Europe/Istanbul", ComplianceSource.WorkOrder, Work, 2, Earlier, "Ada", Approved, work,
            [new ComplianceFile(Guid.Empty, "invoice.pdf", Approved)],
            [new ComplianceForm(sheet.Heading, procedure, sheet.Inspection)],
            [Finding(FindingState.Reopened), Finding(FindingState.Closed)]);
    }

    private static FindingDetails Finding(FindingState state) => new(
        Guid.Empty, 5,
        new FindingItem(
            Guid.Empty, state, FindingSeverity.Critical, true, false, "Is the seal dry?", Guid.Empty, ["Tower"], null, null,
            null, null, Guid.Empty, "Grace", Approved.AddDays(3), "Europe/Istanbul", Approved, Approved, null, 5),
        null, "Ada",
        [
            new FindingCorrectionItem(Second, "The seal was old.", "New ring.", null, "Grace", Approved.AddHours(2)),
            new FindingCorrectionItem(First, "The seal was old.", "Old glue.", "Look twice.", "Grace", Approved.AddHours(-2)),
        ],
        [
            new FindingVerificationItem(
                Guid.Empty, First, VerificationOutcome.Failed, "It still leaks.", null, Approved),
        ],
        false, false, false, false, false, false, false, null, null, false);
}
