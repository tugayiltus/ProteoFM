using System.Globalization;
using System.Text;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Importing;

/// <param name="Position">The number of the row. The first one below the headers is 1.</param>
/// <param name="Cells">The values as they stand in the file.</param>
public sealed record CsvLine(int Position, IReadOnlyList<string> Cells);

/// <summary>A file of values that are separated by commas or semicolons, in UTF-8.</summary>
public sealed record CsvFile(IReadOnlyList<string> Header, IReadOnlyList<CsvLine> Lines)
{
    private const char Quote = '"';
    private const char ByteOrderMark = '\uFEFF';
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Refuses a file that cannot be read without a guess. Rows without any value are left out.</summary>
    public static CsvFile Read(ReadOnlySpan<byte> content, int mostColumns, int mostRows)
    {
        var text = Decode(content);
        if (string.IsNullOrWhiteSpace(text))
        {
            throw Empty();
        }

        var reader = new Reader(text, FindSeparator(text), mostColumns);
        var header = reader.ReadLine();
        var lines = new List<CsvLine>();
        while (reader.HasMore)
        {
            var cells = reader.ReadLine();
            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            if (lines.Count == mostRows)
            {
                throw new RejectedException(RejectionKind.Invalid, "import.too_many_rows");
            }

            lines.Add(new CsvLine(reader.Position, cells));
        }

        return lines.Count == 0 ? throw Empty() : new CsvFile(header, lines);
    }

    private static RejectedException Empty() => new(RejectionKind.Invalid, "import.empty");

    private static string Decode(ReadOnlySpan<byte> content)
    {
        string text;
        try
        {
            text = Strict.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            throw WrongEncoding();
        }

        // The database cannot store this character, and no text file has it.
        return text.Contains('\0', StringComparison.Ordinal) ? throw WrongEncoding() : text.TrimStart(ByteOrderMark);
    }

    private static RejectedException WrongEncoding() => new(RejectionKind.Invalid, "import.encoding");

    /// <summary>Only the headers decide. Values can hold the other sign.</summary>
    private static char FindSeparator(string text)
    {
        var isQuoted = false;
        var hasComma = false;
        var hasSemicolon = false;
        foreach (var sign in text)
        {
            if (sign == Quote)
            {
                isQuoted = !isQuoted;
            }
            else if (!isQuoted)
            {
                if (sign is '\r' or '\n')
                {
                    break;
                }

                hasComma |= sign == ',';
                hasSemicolon |= sign == ';';
            }
        }

        return hasComma && hasSemicolon
            ? throw new RejectedException(RejectionKind.Invalid, "import.separator")
            : hasSemicolon ? ';' : ',';
    }

    private sealed class Reader(string text, char separator, int mostColumns)
    {
        private int at;

        /// <summary>The number of the row that was read last. The headers are 0.</summary>
        public int Position { get; private set; } = -1;

        public bool HasMore => at < text.Length;

        public List<string> ReadLine()
        {
            Position++;
            var cells = new List<string>();
            while (true)
            {
                if (cells.Count == mostColumns)
                {
                    throw new RejectedException(RejectionKind.Invalid, "import.too_many_columns");
                }

                cells.Add(HasMore && text[at] == Quote ? ReadQuoted() : ReadPlain());
                if (!HasMore || text[at] != separator)
                {
                    SkipLineEnd();
                    return cells;
                }

                at++;
            }
        }

        private string ReadPlain()
        {
            var start = at;
            while (HasMore && !IsEnd(text[at]))
            {
                if (text[at] == Quote)
                {
                    throw Broken();
                }

                at++;
            }

            return text[start..at];
        }

        private string ReadQuoted()
        {
            var value = new StringBuilder();
            at++;
            while (true)
            {
                var end = text.IndexOf(Quote, at);
                if (end < 0)
                {
                    throw Broken();
                }

                value.Append(text, at, end - at);
                at = end + 1;
                if (!HasMore || text[at] != Quote)
                {
                    break;
                }

                // Two quotes stand for one.
                value.Append(Quote);
                at++;
            }

            return !HasMore || IsEnd(text[at]) ? value.ToString() : throw Broken();
        }

        private void SkipLineEnd()
        {
            if (HasMore && text[at] == '\r')
            {
                at++;
            }

            // After a carriage return it belongs to the same end, and alone it is an end as well.
            if (HasMore && text[at] == '\n')
            {
                at++;
            }
        }

        private bool IsEnd(char sign) => sign == separator || sign is '\r' or '\n';

        private RejectedException Broken() => new(RejectionKind.Invalid, "import.format")
        {
            Errors = new Dictionary<string, string[]>
            {
                [string.Create(CultureInfo.InvariantCulture, $"rows.{Position}")] = ["invalid"],
            },
        };
    }
}
