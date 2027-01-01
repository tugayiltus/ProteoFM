using System.Globalization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

/// <summary>What the server was offered. It can choose nothing else.</summary>
public sealed record DraftChoices(
    IReadOnlySet<Guid> WorkTypes, IReadOnlySet<Guid> Categories, IReadOnlySet<Guid> Departments, IReadOnlySet<Guid> Grounds);

/// <summary>
/// Takes from the answer of a server only what fits. The source can hold instructions for the server, so the answer is
/// treated like the words of a stranger: a name, a value or an identifier that was not offered is left out.
/// </summary>
public static class DraftReading
{
    /// <summary>A machine is never as sure as a person or a record.</summary>
    public const double MostConfidence = 0.9;

    private const int LongestTime = 40;

    /// <summary>The summary and the steps make one description, with an empty line between them.</summary>
    private const int LongestPart = (Lengths.Description - 2) / 2;

    /// <param name="answer">What the server said.</param>
    /// <param name="choices">What it was offered.</param>
    /// <param name="sourceField">The part of the source that it was asked about.</param>
    /// <param name="now">A target date before it makes no sense.</param>
    /// <returns>The fields that can be used. The first one of a name counts.</returns>
    public static IReadOnlyList<SuggestedField> Read(
        DraftAnswer answer, DraftChoices choices, string sourceField, DateTimeOffset now)
    {
        var read = new Dictionary<string, SuggestedField>(StringComparer.Ordinal);
        foreach (var field in answer.Fields ?? [])
        {
            if (field is { Name: { } name, Value: { } value } && !read.ContainsKey(name)
                && Check(name, value.Trim(), choices, now) is { } fitting)
            {
                var confidence = double.IsFinite(field.Confidence) ? Math.Clamp(field.Confidence, 0, MostConfidence) : 0;
                read[name] = new SuggestedField(
                    name, fitting, fitting, sourceField, SuggestedBy.Machine, confidence, IsChanged: false);
            }
        }

        return [.. read.Values];
    }

    /// <summary>
    /// Puts the answer into the fields. What a person wrote, and what the source says for certain, stays as it is.
    /// </summary>
    public static List<SuggestedField> Merge(IReadOnlyList<SuggestedField> present, IReadOnlyList<SuggestedField> drafted)
    {
        var merged = present.Select(field => IsFree(field) ? drafted.FirstOrDefault(row => row.Name == field.Name) ?? field : field);
        var added = drafted.Where(row => present.All(field => field.Name != row.Name));
        return [.. merged, .. added];
    }

    public static Guid[] Grounds(DraftAnswer answer, DraftChoices choices) =>
        [.. (answer.Grounds ?? []).Where(choices.Grounds.Contains).Distinct()];

    private static bool IsFree(SuggestedField field) => field.By != SuggestedBy.Person && field.Confidence < 1;

    /// <returns>The value in the form in which it is stored, or null when it cannot be used.</returns>
    private static string? Check(string name, string value, DraftChoices choices, DateTimeOffset now) =>
        value.Length == 0 || !FieldChecks.CanBeStored(value)
            ? null
            : name switch
            {
                SuggestionFields.Title or SuggestionFields.AssetLabel => value.Length <= Lengths.Name ? value : null,
                SuggestionFields.Summary or SuggestionFields.Steps =>
                    value.Length <= LongestPart ? value : null,
                SuggestionFields.Symptom => value.Length <= Lengths.Description ? value : null,
                SuggestionFields.WorkType => Choose(value, choices.WorkTypes),
                SuggestionFields.Category => Choose(value, choices.Categories),
                SuggestionFields.Department => Choose(value, choices.Departments),
                SuggestionFields.Priority => Enum.GetNames<WorkPriority>().Contains(value, StringComparer.Ordinal) ? value : null,
                SuggestionFields.Estimate =>
                    int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
                    && minutes is >= 1 and <= WorkOrderService.LongestEstimate
                        ? SuggestionFields.Write(minutes)
                        : null,
                SuggestionFields.DueAt =>
                    value.Length <= LongestTime && SuggestionFields.ReadTime(value) is { } time && time > now
                        ? SuggestionFields.Write(time)
                        : null,

                // Also the asset and the place: the server knows none, so it cannot name one.
                _ => null,
            };

    private static string? Choose(string value, IReadOnlySet<Guid> offered) =>
        Guid.TryParse(value, out var id) && offered.Contains(id) ? id.ToString() : null;
}
