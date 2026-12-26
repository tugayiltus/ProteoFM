using System.Text.Json;

namespace ProteoFM.Modules.Inspections;

public sealed record InspectionPdfFields(
    string Procedure, string State, string Place, string Asset, string Work, string StartedAt, string HandedInAt,
    string HandedInBy, string Score, string Result, string CancelReason);

public sealed record InspectionPdfSignature(
    string Role, string SignedBy, string SignedAt, string Declaration, string Covers, string Note);

/// <summary>The words of a printed inspection in one language.</summary>
public sealed record InspectionPdfTexts(
    string Title, string Version, InspectionPdfFields Fields, IReadOnlyDictionary<InspectionStatus, string> States,
    string NotFinal, string Conforming, string Nonconforming, string Nonconformities, string NoNonconformities,
    string Failed, string Critical, string Yes, string No, string NoAnswer, string NotApplicable, string Accuracy,
    IReadOnlyDictionary<EvidenceCategory, string> Evidence, string MarkedCopy, string NoPicture,
    InspectionPdfSignature Signature, string TimeFormat, string DateFormat, string Printed, string Page)
{
    private const string FallbackLocale = "en";
    private const string ResourceName = "ProteoFM.Modules.Inspections.inspection-pdf.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, InspectionPdfTexts> All { get; } = Load();

    /// <summary>The texts in a language, or in English when there are none.</summary>
    public static InspectionPdfTexts In(string locale) => All.GetValueOrDefault(locale) ?? All[FallbackLocale];

    private static Dictionary<string, InspectionPdfTexts> Load()
    {
        using var stream = typeof(InspectionPdfTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, InspectionPdfTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
