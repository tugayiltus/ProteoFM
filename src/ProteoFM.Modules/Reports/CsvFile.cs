using System.Globalization;
using System.Text;

namespace ProteoFM.Modules.Reports;

/// <summary>Writes a table as CSV that a spreadsheet program opens without questions and without risk.</summary>
public static class CsvFile
{
    private const char Separator = ';';
    private const char Quote = '"';
    private const string LineEnd = "\r\n";

    /// <summary>A spreadsheet program takes text that begins with one of these for a formula.</summary>
    private static readonly char[] FormulaStarts = ['=', '+', '-', '@', '＝', '＋', '－', '＠'];

    private static readonly char[] Quoted = [Separator, Quote, '\r', '\n'];

    /// <param name="headers">The first line.</param>
    /// <param name="rows">Cells with a text, a number, a local time or nothing.</param>
    public static byte[] Write(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<object?>> rows)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        var text = new StringBuilder();
        foreach (var row in rows.Prepend(headers))
        {
            text.AppendJoin(Separator, row.Select(Format)).Append(LineEnd);
        }

        return [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Format(object? cell) => cell switch
    {
        null => string.Empty,
        int number => number.ToString(CultureInfo.InvariantCulture),
        DateTime time => time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        string text => Escape(IsFormula(text) ? $"'{text}" : text),
        _ => throw new ArgumentException($"A cell cannot hold {cell.GetType()}.", nameof(cell)),
    };

    // Spaces and control characters before the sign do not stop every program from reading a formula.
    private static bool IsFormula(string text)
    {
        var first = text.FirstOrDefault(letter => !char.IsWhiteSpace(letter) && !char.IsControl(letter));
        return FormulaStarts.Contains(first) || text.StartsWith('\t') || text.StartsWith('\r');
    }

    private static string Escape(string text) => text.IndexOfAny(Quoted) < 0
        ? text
        : $"{Quote}{text.Replace("\"", "\"\"", StringComparison.Ordinal)}{Quote}";
}
