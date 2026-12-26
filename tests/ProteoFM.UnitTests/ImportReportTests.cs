using System.Text;
using ProteoFM.Modules.Importing;

namespace ProteoFM.UnitTests;

public sealed class ImportReportTests
{
    private const int MostColumns = 10;
    private const int MostRows = 10;

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@SUM(A1)")]
    [InlineData("\t=1")]
    [InlineData("\r=1")]
    [InlineData("\n=1")]
    public void AValueThatLooksLikeAFormulaStaysText(string value)
    {
        var line = Assert.Single(CsvFile.Read(CsvOutput.Write([["header"], [value]]), MostColumns, MostRows).Lines);

        Assert.Equal($"'{value}", Assert.Single(line.Cells));
    }

    [Fact]
    public void WhatIsWrittenCanBeReadAgain()
    {
        string[] cells = ["a\"b", "c,d;e", "f\r\ng", "", "Größe"];

        var content = CsvOutput.Write([["1", "2", "3", "4", "5"], cells]);

        Assert.Equal(Encoding.UTF8.Preamble.ToArray(), content[..3]);
        Assert.Equal(cells, Assert.Single(CsvFile.Read(content, MostColumns, MostRows).Lines).Cells);
    }

    [Fact]
    public void EveryLanguageHasEveryReason()
    {
        Assert.Equal(["de", "en", "es", "fr", "tr"], ImportTexts.All.Keys.Order());
        var codes = ImportTexts.All["en"].Reasons.Keys.Order().ToList();
        Assert.All(ImportTexts.All.Values, texts =>
        {
            Assert.Equal(codes, texts.Reasons.Keys.Order());
            Assert.All(texts.Reasons.Values, text => Assert.False(string.IsNullOrWhiteSpace(text)));
        });
    }

    [Fact]
    public void TheReportNamesRowsAndSaysWhatItLeavesOut()
    {
        var texts = ImportTexts.All["en"];

        var content = texts.WriteReport(
            [new(2, "code", "required", false), new(3, null, "import.column_count", false)], 5);

        var report = CsvFile.Read(content, MostColumns, MostRows);
        Assert.Equal([texts.Row, texts.Column, texts.Code, texts.Reason], report.Header);
        Assert.Equal(["2", "code", "required", texts.Reasons["required"]], report.Lines[0].Cells);
        Assert.Equal(["3", "", "import.column_count", texts.Reasons["import.column_count"]], report.Lines[1].Cells);
        Assert.Contains("2", report.Lines[2].Cells[3], StringComparison.Ordinal);
        Assert.Contains("5", report.Lines[2].Cells[3], StringComparison.Ordinal);
    }
}
