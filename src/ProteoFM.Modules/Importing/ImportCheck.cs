using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Importing;

/// <summary>One row while it is checked.</summary>
/// <param name="position">The number of the row in the file.</param>
/// <param name="data">The values that count.</param>
internal sealed class CheckedRow(int position, List<ImportCell> data)
{
    private readonly List<RowIssue> issues = [];

    public int Position { get; } = position;

    public List<ImportCell> Data { get; } = data;

    public IReadOnlyList<RowIssue> Issues => issues;

    public ImportRowStatus Status { get; private set; } = ImportRowStatus.New;

    /// <summary>The value of a field, or null when the row has none.</summary>
    public string? this[string field] => Data.Find(cell => cell.Field == field)?.Value;

    public void Refuse(string? column, string code)
    {
        Status = ImportRowStatus.Invalid;
        issues.Add(new RowIssue(column, code));
    }

    public void Refuse(IEnumerable<KeyValuePair<string, string[]>> errors)
    {
        foreach (var (field, codes) in errors)
        {
            Refuse(field, codes[0]);
        }
    }

    public void Skip(string column, string code)
    {
        Status = ImportRowStatus.Skipped;
        issues.Add(new RowIssue(column, code));
    }

    /// <summary>Reads a name of a list, whatever its case. A number is not a name.</summary>
    public T? ReadName<T>(string field)
        where T : struct, Enum
    {
        if (this[field] is not { } text)
        {
            Refuse(field, "required");
            return null;
        }

        foreach (var value in Enum.GetValues<T>())
        {
            if (value.ToString().Equals(text, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        Refuse(field, "not_supported");
        return null;
    }

    /// <summary>Refuses every row but the first one with the same value.</summary>
    public static void RefuseRepeats(IEnumerable<CheckedRow> rows, string field, Func<string, string> normalize)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row[field] is { } value && !known.Add(normalize(value)))
            {
                row.Refuse(field, "import.duplicate");
            }
        }
    }
}

/// <summary>What the check of a file found.</summary>
/// <param name="Sources">The records that the rows depend on, with their versions.</param>
/// <param name="CreateAsync">Creates the new rows and gives the id of each record by the number of its row.</param>
internal sealed record ImportPlan(
    IReadOnlyList<string> Sources, Func<CancellationToken, Task<Dictionary<int, Guid>>> CreateAsync)
{
    public static string Source(string kind, Guid id, int version) =>
        string.Create(CultureInfo.InvariantCulture, $"{kind}:{id}:{version}");

    public static string Source(Facility site) => Source("facility", site.Id, site.Version);

    /// <summary>The same as long as neither the result of a row nor a record behind it has changed.</summary>
    public byte[] Hash(IEnumerable<CheckedRow> rows) => SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', [
        .. Sources.Distinct().Order(StringComparer.Ordinal),
        .. rows.Select(row => string.Create(CultureInfo.InvariantCulture, $"{row.Position}:{row.Status}")),
    ])));
}

/// <summary>Knows how the rows of one kind are checked and created.</summary>
internal interface IImportRules
{
    /// <summary>Notes on each row what is wrong with it. It changes nothing in the database.</summary>
    Task<ImportPlan> CheckAsync(
        ActiveSession active, Facility site, IReadOnlyList<CheckedRow> rows, CancellationToken cancellationToken);
}
