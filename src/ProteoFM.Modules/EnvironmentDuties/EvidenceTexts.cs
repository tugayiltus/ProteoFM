using System.Text.Json;
using ProteoFM.Modules.Findings;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>In the order of the file.</summary>
public enum EvidenceSheet
{
    Cover,
    Obligations,
    Periods,
    Thresholds,
    Breaches,
    Documents,
}

/// <summary>The words of an evidence package in one language.</summary>
/// <param name="Columns">In the order of the cells.</param>
/// <param name="Cases">Where the correction of a breach stands.</param>
public sealed record EvidenceTexts(
    string Site, string From, string To, string CreatedAt, string Note, string MissingNote, string Yes, string No,
    IReadOnlyDictionary<EvidenceSheet, string> Sheets,
    IReadOnlyDictionary<EvidenceSheet, IReadOnlyList<string>> Columns,
    IReadOnlyDictionary<EnvironmentMedium, string> Media, IReadOnlyDictionary<EnvironmentPeriodState, string> States,
    IReadOnlyDictionary<EnvironmentBreachKind, string> Kinds, IReadOnlyDictionary<FindingState, string> Cases)
{
    private const string ResourceName = "ProteoFM.Modules.EnvironmentDuties.evidence-texts.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, EvidenceTexts> Languages { get; } = Load();

    private static Dictionary<string, EvidenceTexts> Load()
    {
        using var stream = typeof(EvidenceTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, EvidenceTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
