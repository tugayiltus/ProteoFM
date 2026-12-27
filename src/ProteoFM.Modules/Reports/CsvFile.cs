using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ProteoFM.Modules.Reports;

/// <summary>Writes a table as CSV that a spreadsheet program opens without questions and without risk.</summary>
public static partial class CsvFile
{
    private const char Separator = ';';
    private const char Quote = '"';
    private const string LineEnd = "\r\n";

    private static readonly char[] Quoted = [Separator, ',', '\t', Quote, '\r', '\n'];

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
        decimal number => number.ToString("0.####", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        string text => Escape(FormulaStart().Replace(text, "'")),
        _ => throw new ArgumentException($"A cell cannot hold {cell.GetType()}.", nameof(cell)),
    };

    // A spreadsheet program takes text that begins with one of these signs for a formula, also after spaces and control
    // characters. A program that splits at another separator begins a new cell inside of the text, so the place after
    // each possible separator counts as a beginning too. A tab or a line break at the beginning is never left bare.
    [GeneratedRegex(@"(?<=^|[,;\t\r\n""])(?=[\s\p{C}-[\t\r\n]]*[=+\-@＝＋－＠]|(?<=^)[\t\r\n])", RegexOptions.CultureInvariant)]
    private static partial Regex FormulaStart();

    private static string Escape(string text) => text.IndexOfAny(Quoted) < 0
        ? text
        : $"{Quote}{text.Replace("\"", "\"\"", StringComparison.Ordinal)}{Quote}";
}
