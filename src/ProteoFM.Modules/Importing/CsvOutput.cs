using System.Text;

namespace ProteoFM.Modules.Importing;

/// <summary>Writes a CSV file that a spreadsheet opens as plain text.</summary>
public static class CsvOutput
{
    private const string FormulaSigns = "=+-@\t\r\n";
    private static readonly UTF8Encoding WithMark = new(encoderShouldEmitUTF8Identifier: true);

    public static byte[] Write(IEnumerable<IReadOnlyList<string>> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var text = string.Concat(lines.Select(cells => string.Join(',', cells.Select(Protect)) + "\r\n"));
        return [.. WithMark.Preamble, .. WithMark.GetBytes(text)];
    }

    /// <summary>A spreadsheet runs a value that starts like a formula, in quotes too. An apostrophe stops that.</summary>
    private static string Protect(string value)
    {
        var safe = value.Length > 0 && FormulaSigns.Contains(value[0], StringComparison.Ordinal) ? $"'{value}" : value;
        return $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
