using System.Globalization;
using System.Text;
using SkiaSharp;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Sets text on A4 pages from top to bottom, and begins a new page when one is full.</summary>
internal sealed class PdfPages : IDisposable
{
    // Points: 72 to an inch.
    private const float Width = 595;
    private const float Height = 842;
    private const float Margin = 50;
    private const float FooterHeight = 30;
    private const float LabelWidth = 150;
    private const float TextWidth = Width - (2 * Margin);
    private const float LineSpacing = 1.4f;
    private const float FooterSize = 8;
    private const char Space = ' ';

    // Never a letter. Normalize refuses a text that has it.
    private const string NoLetter = "\uFFFE";
    private static readonly SKTypeface Regular = LoadFont("NotoSans-Regular");
    private static readonly SKTypeface Bold = LoadFont("NotoSans-Bold");
    private static readonly SKColor Ink = new(0x1f, 0x29, 0x33);
    private static readonly SKColor Pale = new(0x5b, 0x67, 0x73);

    private readonly List<List<Line>> pages = [[]];
    private float top = Margin;

    private sealed record Line(string Text, float X, float Y, SKFont Font, SKColor Color);

    private readonly Dictionary<(float Size, bool IsBold), SKFont> fonts = [];

    public void Dispose()
    {
        foreach (var font in fonts.Values)
        {
            font.Dispose();
        }
    }

    public void AddText(string text, float size, bool isBold = false, bool isPale = false)
    {
        var font = FontOf(size, isBold);
        foreach (var line in Wrap(text, font, TextWidth))
        {
            Place(size, (line, Margin, font, isPale ? Pale : Ink));
        }
    }

    /// <summary>A label with its value beside it.</summary>
    public void AddField(string label, string value, float size)
    {
        var font = FontOf(size, isBold: false);
        var labels = Wrap(label, font, LabelWidth - size);
        var values = Wrap(value, font, TextWidth - LabelWidth);
        for (var row = 0; row < Math.Max(labels.Count, values.Count); row++)
        {
            Place(
                size,
                (row < labels.Count ? labels[row] : string.Empty, Margin, font, Pale),
                (row < values.Count ? values[row] : string.Empty, Margin + LabelWidth, font, Ink));
        }
    }

    public void AddSpace(float height) => top += height;

    /// <summary>Begins a new page unless this much room is left, so that a heading does not stand alone.</summary>
    public void Keep(float height)
    {
        if (top + height > Height - Margin - FooterHeight)
        {
            pages.Add([]);
            top = Margin;
        }
    }

    /// <param name="metadata">What a reader shows about the file.</param>
    /// <param name="footer">The line at the bottom of a page, by its number and the number of all pages.</param>
    public byte[] Write(SKDocumentPdfMetadata metadata, Func<int, int, string> footer)
    {
        using var stream = new MemoryStream();
        using (var document = SKDocument.CreatePdf(stream, metadata))
        using (var paint = new SKPaint())
        {
            for (var page = 0; page < pages.Count; page++)
            {
                var canvas = document.BeginPage(Width, Height);
                foreach (var line in pages[page])
                {
                    paint.Color = line.Color;
                    canvas.DrawText(line.Text, line.X, line.Y, SKTextAlign.Left, line.Font, paint);
                }

                paint.Color = Pale;
                canvas.DrawText(
                    footer(page + 1, pages.Count), Margin, Height - Margin, SKTextAlign.Left,
                    FontOf(FooterSize, isBold: false), paint);
                document.EndPage();
            }

            document.Close();
        }

        return stream.ToArray();
    }

    /// <summary>Breaks at spaces, and inside a word only when the word is wider than the column.</summary>
    private static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>();
        foreach (var paragraph in Clean(text).Split('\n'))
        {
            var line = string.Empty;
            foreach (var word in paragraph.Split(Space))
            {
                var longer = line.Length == 0 ? word : line + Space + word;
                if (font.MeasureText(longer) <= width)
                {
                    line = longer;
                    continue;
                }

                if (line.Length > 0)
                {
                    lines.Add(line);
                }

                line = BreakWord(word, font, width, lines);
            }

            lines.Add(line);
        }

        return lines;
    }

    /// <returns>The rest of the word, which begins the next line.</returns>
    private static string BreakWord(string word, SKFont font, float width, List<string> lines)
    {
        var part = new StringBuilder();
        var elements = StringInfo.GetTextElementEnumerator(word);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            if (part.Length > 0 && font.MeasureText(part + element) > width)
            {
                lines.Add(part.ToString());
                part.Clear();
            }

            part.Append(element);
        }

        return part.ToString();
    }

    /// <summary>Joins letters with their accents, for which the font has one sign, and drops signs without a shape.</summary>
    private static string Clean(string text)
    {
        var plain = text.Replace(NoLetter, string.Empty, StringComparison.Ordinal).Normalize(NormalizationForm.FormC)
            .ReplaceLineEndings("\n").Replace('\t', Space);
        return string.Concat(plain.Where(sign => sign == '\n' || !char.IsControl(sign)));
    }

    private static SKTypeface LoadFont(string name)
    {
        using var stream = typeof(PdfPages).Assembly.GetManifestResourceStream($"ProteoFM.Modules.Fonts.{name}.ttf")!;
        return SKTypeface.FromStream(stream);
    }

    private void Place(float size, params ReadOnlySpan<(string Text, float X, SKFont Font, SKColor Color)> columns)
    {
        var height = size * LineSpacing;
        Keep(height);
        foreach (var column in columns)
        {
            pages[^1].Add(new Line(column.Text, column.X, top + size, column.Font, column.Color));
        }

        top += height;
    }

    private SKFont FontOf(float size, bool isBold)
    {
        if (!fonts.TryGetValue((size, isBold), out var font))
        {
            font = new SKFont(isBold ? Bold : Regular, size) { Subpixel = true, Hinting = SKFontHinting.None };
            fonts.Add((size, isBold), font);
        }

        return font;
    }
}
