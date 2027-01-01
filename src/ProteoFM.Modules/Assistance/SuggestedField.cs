using System.Globalization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

/// <summary>Where the present value of a field comes from.</summary>
public enum SuggestedBy
{
    Source,
    Machine,
    Person,
}

/// <param name="Name">One of <see cref="SuggestionFields"/>.</param>
/// <param name="Value">An identifier, a number or a time in the form of the API, or a text.</param>
/// <param name="Proposed">The last value that no person wrote.</param>
/// <param name="SourceField">The part of the source that it was taken from.</param>
/// <param name="Confidence">From 0 to 1. The value 1 means that nobody guessed.</param>
/// <param name="IsChanged">True when a person wrote something else than was proposed.</param>
public sealed record SuggestedField(
    string Name, string? Value, string? Proposed, string SourceField, SuggestedBy By, double Confidence, bool IsChanged)
{
    public static SuggestedField Of(string name, string? value, string sourceField, double confidence) =>
        new(name, value, value, sourceField, SuggestedBy.Source, value is null ? 0 : confidence, IsChanged: false);

    public static SuggestedField Of(string name, Guid? id, string sourceField, double confidence) =>
        Of(name, id?.ToString(), sourceField, confidence);

    /// <summary>What a person writes counts. A value that they leave as it is keeps its origin.</summary>
    public SuggestedField With(string? value) => value == Value
        ? this
        : this with { Value = value, By = SuggestedBy.Person, Confidence = 1, IsChanged = value != Proposed };
}

/// <summary>The names of the fields. There is none for a cause, and an unknown name is never stored.</summary>
public static class SuggestionFields
{
    public const string Title = "title";
    public const string WorkType = "workTypeId";
    public const string Category = "categoryId";
    public const string Priority = "priority";
    public const string Summary = "summary";

    /// <summary>What the person noticed, in their words. It stays apart from the suggested type and category.</summary>
    public const string Symptom = "symptom";

    public const string Steps = "steps";
    public const string Asset = "assetId";
    public const string Location = "locationId";
    public const string Department = "departmentId";
    public const string Estimate = "estimateMinutes";
    public const string DueAt = "dueAt";

    /// <summary>What the server thinks the asset is called. The application itself looks for the asset.</summary>
    public const string AssetLabel = "assetLabel";

    /// <summary>In the order of the screen.</summary>
    public static readonly IReadOnlyList<string> All =
        [Title, WorkType, Category, Priority, Summary, Symptom, Steps, Asset, Location, Department, Estimate, DueAt];

    /// <summary>What has to be there before there can be work.</summary>
    public static readonly IReadOnlyList<string> Required = [Title, WorkType, Priority, Summary];

    public static string? ValueOf(this IReadOnlyList<SuggestedField> fields, string name) =>
        fields.FirstOrDefault(field => field.Name == name)?.Value;

    internal static Guid? IdOf(this IReadOnlyList<SuggestedField> fields, string name) =>
        Guid.TryParse(fields.ValueOf(name), out var id) ? id : null;

    internal static string? Write(DateTimeOffset? time) =>
        time?.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    internal static string? Write(int? number) => number?.ToString(CultureInfo.InvariantCulture);

    internal static DateTimeOffset? ReadTime(string? value) => DateTimeOffset.TryParse(
        value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
        ? time
        : null;

    internal static int? ReadNumber(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>What the work says: first what happened, then what to do.</summary>
    internal static string DescriptionOf(string? summary, string? steps) =>
        steps is null ? summary ?? "" : $"{summary}\n\n{steps}";

    /// <summary>The first line of a text, short enough for a title.</summary>
    internal static string TitleOf(string text)
    {
        var line = text.Split('\n', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        return FieldChecks.Cut(line, Lengths.Name);
    }
}
