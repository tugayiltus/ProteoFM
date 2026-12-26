using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Importing;

/// <param name="Header">The header in the file.</param>
/// <param name="Field">The field that the column stands for, or null to leave the column out.</param>
public sealed record ColumnChoice(string Header, string? Field);

/// <summary>Which column of a file stands for which field.</summary>
public sealed class ImportMapping
{
    private readonly string?[] fields;

    private ImportMapping(string?[] fields)
    {
        this.fields = fields;
        Hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(fields));
    }

    /// <summary>The same for the same columns, whoever named them.</summary>
    public byte[] Hash { get; }

    /// <summary>
    /// A header that is the name of a field needs no choice. Every other one has to be mapped or left out by a person,
    /// and nothing is guessed. A column without a header and without any value does not count, because spreadsheets add
    /// them. The errors name columns by their number.
    /// </summary>
    public static ImportMapping Create(
        ImportKind kind, CsvFile content, IReadOnlyList<ColumnChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(choices);
        var errors = new Dictionary<string, string[]>();
        var names = content.Header.Select(name => name.Trim()).ToArray();
        var chosen = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var choice in choices)
        {
            if (choice?.Header is null || !names.Contains(choice.Header.Trim(), StringComparer.Ordinal)
                || !chosen.TryAdd(choice.Header.Trim(), choice.Field))
            {
                errors["mapping"] = ["not_supported"];
            }
        }

        var isLeftOut = names.Select((name, index) =>
            (chosen.TryGetValue(name, out var field) && field is null)
            || (name.Length == 0 && !HasValues(content, index))).ToArray();
        var fields = new string?[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            if (isLeftOut[index])
            {
                continue;
            }

            var name = names[index];
            fields[index] = ImportFields.Find(kind, chosen.GetValueOrDefault(name) ?? name);
            var error = name.Length == 0 ? "required"
                : names.Where((other, at) => !isLeftOut[at] && other.Equals(name, StringComparison.OrdinalIgnoreCase))
                    .Count() > 1 ? "import.column_duplicate"
                : fields[index] is not { } found ? "import.column_unknown"
                : Array.IndexOf(fields, found) < index ? "import.column_duplicate"
                : null;
            if (error is not null)
            {
                errors[string.Create(CultureInfo.InvariantCulture, $"columns.{index + 1}")] = [error];
            }
        }

        foreach (var missing in ImportFields.RequiredOf(kind).Except(fields))
        {
            errors[$"fields.{missing}"] = ["required"];
        }

        return errors.Count == 0
            ? new ImportMapping(fields)
            : throw new RejectedException(RejectionKind.Invalid, "import.mapping") { Errors = errors };
    }

    /// <summary>The values that count, without the spaces around them.</summary>
    public List<ImportCell> Apply(IReadOnlyList<string> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        return [.. fields.Zip(cells)
            .Where(pair => pair.First is not null && !string.IsNullOrWhiteSpace(pair.Second))
            .Select(pair => new ImportCell(pair.First!, pair.Second.Trim()))];
    }

    private static bool HasValues(CsvFile content, int column) => content.Lines.Any(
        line => line.Cells.Count > column && !string.IsNullOrWhiteSpace(line.Cells[column]));
}
