using System.Text.Json;
using ProteoFM.Modules.Findings;

namespace ProteoFM.Modules.Compliance;

public sealed record CompliancePdfFields(
    string Work, string Inspection, string Number, string Replaces, string ClosedAt, string ClosedBy,
    string HandedInAt, string HandedInBy);

public sealed record CompliancePdfFinding(
    string State, string Severity, string Description, string Responsible, string Due, string CorrectiveWork,
    string RootCause, string Correction, string Prevention, string Verification);

/// <summary>The words of a record in one language. None of them promises an official certificate.</summary>
public sealed record CompliancePdfTexts(
    string Title, string WorkOrder, string Inspection, string Notice, CompliancePdfFields Fields, string Files,
    string Findings, string NoFindings, string OpenFindings, IReadOnlyDictionary<FindingSeverity, string> Severities,
    IReadOnlyDictionary<FindingState, string> States, CompliancePdfFinding Finding, string SignedBy,
    IReadOnlyDictionary<VerificationOutcome, string> Outcomes, string Unknown, string TimeFormat, string Page)
{
    private const string FallbackLocale = "en";
    private const string ResourceName = "ProteoFM.Modules.Compliance.compliance-pdf.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, CompliancePdfTexts> All { get; } = Load();

    /// <summary>The texts in a language, or in English when there are none.</summary>
    public static CompliancePdfTexts In(string locale) => All.GetValueOrDefault(locale) ?? All[FallbackLocale];

    private static Dictionary<string, CompliancePdfTexts> Load()
    {
        using var stream = typeof(CompliancePdfTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, CompliancePdfTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
