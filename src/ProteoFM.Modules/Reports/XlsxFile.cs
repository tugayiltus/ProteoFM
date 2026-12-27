using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace ProteoFM.Modules.Reports;

/// <param name="Name">At most 31 characters.</param>
/// <param name="Headers">The first line, in bold.</param>
/// <param name="Rows">Cells with a text, a number, a local time or nothing.</param>
public sealed record XlsxSheet(string Name, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<object?>> Rows);

/// <summary>
/// Writes the few parts of the open format that a plain table needs (ADR-0024). Text stands in cells of the type text,
/// so it is never read as a formula.
/// </summary>
public static class XlsxFile
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string TypePrefix = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
    private const string RelationsType = "application/vnd.openxmlformats-package.relationships+xml";

    // Positions in the list of cell formats of the styles.
    private const string DateStyle = "1";
    private const string HeaderStyle = "2";

    /// <summary>The number of the built-in format for a date with a time, which follows the language of the program.</summary>
    private const string DateFormat = "22";

    // Widths in characters. A date with a time takes at most 19 of them in the five languages.
    private const int DateLength = 19;
    private const int Padding = 2;
    private const int WidestColumn = 60;

    public static byte[] Write(IReadOnlyList<XlsxSheet> sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            WritePart(archive, "[Content_Types].xml", xml => WriteContentTypes(xml, sheets.Count));
            WritePart(archive, "_rels/.rels", xml => WriteRelations(xml, [("officeDocument", "xl/workbook.xml")]));
            WritePart(archive, "xl/workbook.xml", xml => WriteWorkbook(xml, sheets));
            WritePart(archive, "xl/_rels/workbook.xml.rels", xml => WriteRelations(
                xml,
                [.. sheets.Select((_, index) => ("worksheet", $"worksheets/sheet{index + 1}.xml")),
                    ("styles", "styles.xml")]));
            WritePart(archive, "xl/styles.xml", WriteStyles);
            foreach (var (index, sheet) in sheets.Index())
            {
                WritePart(archive, $"xl/worksheets/sheet{index + 1}.xml", xml => WriteSheet(xml, sheet));
            }
        }

        return file.ToArray();
    }

    private static void WritePart(ZipArchive archive, string name, Action<XmlWriter> write)
    {
        using var stream = archive.CreateEntry(name, CompressionLevel.Fastest).Open();
        using var xml = XmlWriter.Create(stream);
        write(xml);
    }

    private static void WriteContentTypes(XmlWriter xml, int sheets)
    {
        void Override(string part, string type)
        {
            xml.WriteStartElement("Override", ContentTypes);
            xml.WriteAttributeString("PartName", part);
            xml.WriteAttributeString("ContentType", $"{TypePrefix}{type}+xml");
            xml.WriteEndElement();
        }

        xml.WriteStartElement("Types", ContentTypes);
        xml.WriteStartElement("Default", ContentTypes);
        xml.WriteAttributeString("Extension", "rels");
        xml.WriteAttributeString("ContentType", RelationsType);
        xml.WriteEndElement();
        Override("/xl/workbook.xml", "sheet.main");
        Override("/xl/styles.xml", "styles");
        for (var number = 1; number <= sheets; number++)
        {
            Override($"/xl/worksheets/sheet{number}.xml", "worksheet");
        }

        xml.WriteEndElement();
    }

    private static void WriteRelations(XmlWriter xml, IReadOnlyList<(string Type, string Target)> targets)
    {
        xml.WriteStartElement("Relationships", PackageRelations);
        foreach (var (index, (type, target)) in targets.Index())
        {
            xml.WriteStartElement("Relationship", PackageRelations);
            xml.WriteAttributeString("Id", RelationId(index));
            xml.WriteAttributeString("Type", $"{Relations}/{type}");
            xml.WriteAttributeString("Target", target);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static void WriteWorkbook(XmlWriter xml, IReadOnlyList<XlsxSheet> sheets)
    {
        xml.WriteStartElement("workbook", Main);
        xml.WriteStartElement("sheets", Main);
        foreach (var (index, sheet) in sheets.Index())
        {
            xml.WriteStartElement("sheet", Main);
            xml.WriteAttributeString("name", sheet.Name);
            xml.WriteAttributeString("sheetId", Number(index + 1));
            xml.WriteAttributeString("r", "id", Relations, RelationId(index));
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    /// <summary>Two fonts, the two fills that every program expects, and three cell formats: plain, time, heading.</summary>
    private static void WriteStyles(XmlWriter xml)
    {
        xml.WriteStartElement("styleSheet", Main);
        xml.WriteRaw(
            $"""
            <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="{DateFormat}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs>
            """);
        xml.WriteEndElement();
    }

    private static void WriteSheet(XmlWriter xml, XlsxSheet sheet)
    {
        xml.WriteStartElement("worksheet", Main);
        WriteWidths(xml, sheet);
        xml.WriteStartElement("sheetData", Main);
        WriteRow(xml, sheet.Headers, HeaderStyle);
        foreach (var row in sheet.Rows)
        {
            WriteRow(xml, row, null);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    /// <summary>A program shows a date as signs when its column is too narrow.</summary>
    private static void WriteWidths(XmlWriter xml, XlsxSheet sheet)
    {
        xml.WriteStartElement("cols", Main);
        for (var column = 0; column < sheet.Headers.Count; column++)
        {
            var longest = sheet.Rows.Select(row => LengthOf(row[column])).Append(sheet.Headers[column].Length).Max();
            xml.WriteStartElement("col", Main);
            xml.WriteAttributeString("min", Number(column + 1));
            xml.WriteAttributeString("max", Number(column + 1));
            xml.WriteAttributeString("width", Number(Math.Min(longest + Padding, WidestColumn)));
            xml.WriteAttributeString("customWidth", "1");
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static int LengthOf(object? cell) => cell switch
    {
        DateTime => DateLength,
        string text => text.Length,
        int number => Number(number).Length,
        decimal number => Number(number).Length,
        _ => 0,
    };

    private static void WriteRow(XmlWriter xml, IReadOnlyList<object?> cells, string? textStyle)
    {
        xml.WriteStartElement("row", Main);
        foreach (var cell in cells)
        {
            xml.WriteStartElement("c", Main);
            switch (cell)
            {
                case null:
                    break;
                case int number:
                    xml.WriteElementString("v", Main, Number(number));
                    break;
                case decimal number:
                    xml.WriteElementString("v", Main, Number(number));
                    break;
                case DateTime time:
                    xml.WriteAttributeString("s", DateStyle);
                    xml.WriteElementString("v", Main, time.ToOADate().ToString(CultureInfo.InvariantCulture));
                    break;
                case string text:
                    WriteText(xml, text, textStyle);
                    break;
                default:
                    throw new ArgumentException($"A cell cannot hold {cell.GetType()}.", nameof(cells));
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static void WriteText(XmlWriter xml, string text, string? style)
    {
        if (style is not null)
        {
            xml.WriteAttributeString("s", style);
        }

        xml.WriteAttributeString("t", "inlineStr");
        xml.WriteStartElement("is", Main);
        xml.WriteStartElement("t", Main);
        xml.WriteAttributeString("xml", "space", null, "preserve");
        xml.WriteString(Printable(text));
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    /// <summary>Leaves out the control characters and broken pairs that the format cannot hold.</summary>
    private static string Printable(string text)
    {
        var kept = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (index + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[index + 1], text[index]))
            {
                kept.Append(text, index++, 2);
            }
            else if (XmlConvert.IsXmlChar(text[index]))
            {
                kept.Append(text[index]);
            }
        }

        return kept.ToString();
    }

    private static string RelationId(int index) => $"rId{Number(index + 1)}";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
