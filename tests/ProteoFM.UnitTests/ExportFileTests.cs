using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using ProteoFM.Modules.Reports;

namespace ProteoFM.UnitTests;

public sealed class ExportFileTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [Fact]
    public void ACsvBeginsWithTheByteOrderMarkAndHasSemicolons()
    {
        var file = CsvFile.Write(["Number", "Minutes", "Due"], [["Çelik", 90, new DateTime(2026, 12, 25, 23, 59, 0)]]);

        Assert.Equal([0xEF, 0xBB, 0xBF], file[..3]);
        Assert.Equal("Number;Minutes;Due\r\nÇelik;90;2026-12-25 23:59\r\n", Encoding.UTF8.GetString(file[3..]));
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+1", "'+1")]
    [InlineData("-1", "'-1")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("  =1+1", "'  =1+1")]
    [InlineData("\t=1", "\"'\t'=1\"")]
    [InlineData("Pump,=1+1", "\"Pump,'=1+1\"")]
    [InlineData("Pump, =1+1", "\"Pump,' =1+1\"")]
    [InlineData("Pump;@A1", "\"Pump;'@A1\"")]
    [InlineData("Pump\t=1+1", "\"Pump\t'=1+1\"")]
    [InlineData("Pump\n＝1", "\"Pump\n'＝1\"")]
    [InlineData("Pump\"=1", "\"Pump\"\"'=1\"")]
    [InlineData("Pump, 2-3 m", "\"Pump, 2-3 m\"")]
    [InlineData("Pump\t2", "\"Pump\t2\"")]
    [InlineData("Pump A-1 (2+1)", "Pump A-1 (2+1)")]
    [InlineData("＝1", "'＝1")]
    [InlineData("=A1;B1", "\"'=A1;B1\"")]
    [InlineData("a = b", "a = b")]
    [InlineData("Say \"no\"", "\"Say \"\"no\"\"\"")]
    [InlineData("one\ntwo", "\"one\ntwo\"")]
    public void TextIsQuotedAndNeverAFormula(string text, string expected)
    {
        var file = CsvFile.Write(["Title"], [[text]]);

        Assert.Equal($"Title\r\n{expected}\r\n", Encoding.UTF8.GetString(file[3..]));
    }

    [Fact]
    public void AnXlsxKeepsTheTypeOfEachCell()
    {
        var cells = Rows(Write("=1+1", 90, new DateTime(2026, 12, 25, 12, 0, 0), null), 1)[1];

        Assert.Equal("inlineStr", cells[0].Attribute("t")?.Value);
        Assert.Equal("=1+1", cells[0].Value);
        Assert.Null(cells[1].Attribute("t"));
        Assert.Equal("90", cells[1].Element(Main + "v")?.Value);
        Assert.Equal("1", cells[2].Attribute("s")?.Value);
        Assert.Equal("46381.5", cells[2].Element(Main + "v")?.Value);
        Assert.True(cells[3].IsEmpty);
    }

    [Fact]
    public void AColumnOfAnXlsxIsWideEnoughForADate()
    {
        var sheet = Read(Write("Pump", new DateTime(2026, 12, 25, 12, 0, 0), new string('a', 500)), "xl/worksheets/sheet1.xml");
        var columns = sheet.Descendants(Main + "col").ToList();

        Assert.Equal(["7", "21", "60"], columns.Select(column => column.Attribute("width")?.Value));
        Assert.Equal(["1", "2", "3"], columns.Select(column => column.Attribute("min")?.Value));
        Assert.Equal("cols", sheet.Root!.Elements().First().Name.LocalName);
    }

    [Fact]
    public void AnXlsxHasNoFormulaAndNamesItsSheets()
    {
        var file = Write("=HYPERLINK(\"https://example.test\")");

        Assert.Empty(Read(file, "xl/worksheets/sheet1.xml").Descendants(Main + "f"));
        Assert.Equal(
            ["Work & more", "Filters"],
            Read(file, "xl/workbook.xml").Descendants(Main + "sheet").Select(sheet => sheet.Attribute("name")!.Value));
    }

    [Fact]
    public void AnXlsxLeavesOutWhatXmlCannotHold()
    {
        var cells = Rows(Write("a\u0001b\ud83d\ude00\ud83dc <d>"), 1)[1];

        Assert.Equal("ab\ud83d\ude00c <d>", cells[0].Value);
    }

    [Fact]
    public void EveryPartOfAnXlsxIsListed()
    {
        var file = Write("Pump");
        using var archive = new ZipArchive(new MemoryStream(file));
        var listed = Read(file, "[Content_Types].xml").Root!.Elements()
            .Select(part => part.Attribute("PartName")?.Value).OfType<string>().Order();

        Assert.Equal(
            archive.Entries.Select(entry => $"/{entry.FullName}")
                .Where(name => name.StartsWith("/xl/", StringComparison.Ordinal)
                    && !name.EndsWith(".rels", StringComparison.Ordinal))
                .Order(),
            listed);
    }

    private static byte[] Write(params object?[] cells) => XlsxFile.Write(
    [
        new XlsxSheet("Work & more", [.. cells.Select(_ => "Title")], [cells]),
        new XlsxSheet("Filters", ["Filter", "Value"], []),
    ]);

    private static List<List<XElement>> Rows(byte[] file, int sheet) =>
        [.. Read(file, $"xl/worksheets/sheet{sheet}.xml").Descendants(Main + "row").Select(row => row.Elements().ToList())];

    private static XDocument Read(byte[] file, string part)
    {
        using var archive = new ZipArchive(new MemoryStream(file));
        using var stream = archive.GetEntry(part)!.Open();
        return XDocument.Load(stream);
    }
}
