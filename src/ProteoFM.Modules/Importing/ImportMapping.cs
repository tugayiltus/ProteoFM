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
    /// and nothing is guessed. The errors name columns by their number.
    /// </summary>
    public static ImportMapping Create(
        ImportKind kind, IReadOnlyList<string> header, IReadOnlyList<ColumnChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(choices);
        var errors = new Dictionary<string, string[]>();
        var names = header.Select(name => name.Trim()).ToArray();
        var chosen = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var choice in choices)
        {
            if (choice?.Header is null || !names.Contains(choice.Header.Trim(), StringComparer.Ordinal)
                || !chosen.TryAdd(choice.Header.Trim(), choice.Field))
            {
                errors["mapping"] = ["not_supported"];
            }
        }

        var fields = new string?[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            var isChosen = chosen.TryGetValue(name, out var field);
            fields[index] = field is null && isChosen ? null : ImportFields.Find(kind, field ?? name);
            var error = name.Length == 0 ? "required"
                : names.Count(other => other.Equals(name, StringComparison.OrdinalIgnoreCase)) > 1
                    ? "import.column_duplicate"
                : fields[index] is null && (!isChosen || field is not null) ? "import.column_unknown"
                : fields[index] is { } found && Array.IndexOf(fields, found) < index ? "import.column_duplicate"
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
}
