using System.Globalization;
using System.Text.Json;

namespace ProteoFM.Modules.Importing;

/// <param name="Row">A header of the report, like the next three.</param>
/// <param name="Column">The name of the field.</param>
/// <param name="Code">The code of the reason.</param>
/// <param name="Reason">The reason in words.</param>
/// <param name="More">Says that the report does not have every error.</param>
/// <param name="Reasons">The reasons by their code.</param>
public sealed record ImportTexts(
    string Row, string Column, string Code, string Reason, string More, IReadOnlyDictionary<string, string> Reasons)
{
    private const string ResourceName = "ProteoFM.Modules.Importing.import-texts.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, ImportTexts> All { get; } = Load();

    /// <summary>The report of faulty rows. It names fields and reasons, never a value of the file.</summary>
    /// <param name="issues">The errors with the number of their row.</param>
    /// <param name="total">The number of all errors, also of those that are not listed.</param>
    public byte[] WriteReport(IReadOnlyList<ImportIssue> issues, int total)
    {
        ArgumentNullException.ThrowIfNull(issues);
        List<string[]> lines =
        [
            [Row, Column, Code, Reason],
            .. issues.Select(issue => new[]
            {
                issue.Row.ToString(CultureInfo.InvariantCulture), issue.Column ?? string.Empty, issue.Code,
                Reasons[issue.Code],
            }),
        ];
        if (total > issues.Count)
        {
            lines.Add(
            [
                string.Empty, string.Empty, string.Empty,
                More.Replace("{shown}", issues.Count.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                    .Replace("{total}", total.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal),
            ]);
        }

        return CsvOutput.Write(lines);
    }

    private static Dictionary<string, ImportTexts> Load()
    {
        using var stream = typeof(ImportTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, ImportTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
