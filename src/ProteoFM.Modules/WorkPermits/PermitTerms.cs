using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkPermits;

/// <summary>What a version of a permit type says.</summary>
/// <param name="Risks">What can happen.</param>
/// <param name="Preconditions">What has to be true at the place before the work starts. The start confirms each of them.</param>
/// <param name="Measures">What protects the people while they work.</param>
/// <param name="SkillIds">The skills that everybody of the crew must have, for example a certificate for work at height.</param>
/// <param name="LongestHours">The longest period of one permit.</param>
public sealed record PermitTerms(
    [property: JsonRequired] IReadOnlyList<string> Risks, [property: JsonRequired] IReadOnlyList<string> Preconditions,
    [property: JsonRequired] IReadOnlyList<string> Measures, [property: JsonRequired] IReadOnlyList<Guid> SkillIds,
    [property: JsonRequired] int LongestHours)
{
    /// <summary>One week. Longer work gets a renewal, so that somebody looks at the place again.</summary>
    public const int MostHours = 7 * 24;

    private const int DefaultHours = 8;
    private const int MostLines = 30;
    private const int MostSkills = 20;

    public static PermitTerms Empty { get; } = new([], [], [], [], DefaultHours);

    /// <summary>What cannot even be stored.</summary>
    internal static void Check(PermitTerms? terms)
    {
        var errors = new Dictionary<string, string[]>();
        if (terms is null)
        {
            errors["terms"] = ["required"];
            throw Refusal(errors);
        }

        CheckLines(errors, "risks", terms.Risks);
        CheckLines(errors, "preconditions", terms.Preconditions);
        CheckLines(errors, "measures", terms.Measures);
        if (terms.SkillIds is null || terms.SkillIds.Count > MostSkills
            || terms.SkillIds.Distinct().Count() != terms.SkillIds.Count)
        {
            errors["skillIds"] = ["not_supported"];
        }

        if (terms.LongestHours is < 1 or > MostHours)
        {
            errors["longestHours"] = ["work_permit_type.hours_range"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>True when a crew that reads these terms knows the risks, what to check and how to protect itself.</summary>
    internal bool IsComplete => Risks.Count > 0 && Preconditions.Count > 0 && Measures.Count > 0;

    internal PermitTerms Trimmed() => this with
    {
        Risks = [.. Risks.Select(line => line.Trim())],
        Preconditions = [.. Preconditions.Select(line => line.Trim())],
        Measures = [.. Measures.Select(line => line.Trim())],
    };

    private static void CheckLines(Dictionary<string, string[]> errors, string field, IReadOnlyList<string>? lines)
    {
        if (lines is null || lines.Count > MostLines)
        {
            errors[field] = ["not_supported"];
            return;
        }

        foreach (var line in lines)
        {
            errors.CheckText(field, line, Lengths.Reason);
        }
    }

    private static RejectedException Refusal(Dictionary<string, string[]> errors) =>
        new(RejectionKind.Invalid, "validation.failed") { Errors = errors };
}

/// <summary>How the terms stand in the database.</summary>
public static class PermitTermsJson
{
    private const int Format = 1;

    private static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Strict)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Write(PermitTerms terms) => JsonSerializer.Serialize(new Stored(Format, terms), Options);

    public static PermitTerms Read(string json) =>
        JsonSerializer.Deserialize<Stored>(json, Options) is { Format: Format } stored
            ? stored.Terms
            : throw new JsonException("The stored terms have an unknown format.");

    private sealed record Stored(int Format, PermitTerms Terms);
}
