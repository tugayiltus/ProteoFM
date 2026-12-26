using System.Text;
using ProteoFM.Modules.Importing;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class CsvFileTests
{
    private const int MostColumns = 3;
    private const int MostRows = 4;

    [Theory]
    [InlineData("code,name\nA,One", "A", "One")]
    [InlineData("code;name\r\nA;One\r\n", "A", "One")]
    [InlineData("\uFEFFcode,name\rA,One\r", "A", "One")]
    [InlineData("code;name\nA;One, two", "A", "One, two")]
    [InlineData("code,name\n\"A\",\"One, two; three\"", "A", "One, two; three")]
    [InlineData("code,name\nA,\"The \"\"big\"\" one\"", "A", "The \"big\" one")]
    [InlineData("code,name\nA,\"One\r\ntwo\"\n", "A", "One\r\ntwo")]
    [InlineData("\"code,x\";name\nA;", "A", "")]
    [InlineData("code,name\nA,Größe Ğ 東", "A", "Größe Ğ 東")]
    public void ReadsBothSeparatorsQuotesAndEveryLineEnd(string text, string first, string second)
    {
        var file = Read(text);

        Assert.Equal(2, file.Header.Count);
        var line = Assert.Single(file.Lines);
        Assert.Equal(1, line.Position);
        Assert.Equal([first, second], line.Cells);
    }

    [Fact]
    public void TheMarkIsNoPartOfTheFirstHeader() =>
        Assert.Equal("code", Read("\uFEFFcode,name\nA,One").Header[0]);

    [Fact]
    public void ARowWithoutValuesIsLeftOutAndKeepsItsNumber()
    {
        var file = Read("code,name\n\nA,One\n , \nB,Two\n\n");

        Assert.Equal([2, 4], file.Lines.Select(line => line.Position));
    }

    [Fact]
    public void ALineBreakInAValueIsNoNewRow()
    {
        var file = Read("code,name\nA,\"One\ntwo\"\nB,Three");

        Assert.Equal([1, 2], file.Lines.Select(line => line.Position));
    }

    [Fact]
    public void ARowKeepsMoreOrFewerValuesThanThereAreHeaders()
    {
        var file = Read("code,name\nA\nB,Two,Three");

        Assert.Equal([1, 3], file.Lines.Select(line => line.Cells.Count));
    }

    [Theory]
    [InlineData("", "import.empty")]
    [InlineData(" \r\n ", "import.empty")]
    [InlineData("code,name", "import.empty")]
    [InlineData("code,name\n,\n", "import.empty")]
    [InlineData("code,name;type\nA,One;Area", "import.separator")]
    [InlineData("code\0,name\nA,One", "import.encoding")]
    [InlineData("a,b,c\n1,2,3,4", "import.too_many_columns")]
    [InlineData("a,b,c,d\n1", "import.too_many_columns")]
    [InlineData("code\n1\n2\n3\n4\n5", "import.too_many_rows")]
    public void RefusesAFileThatIsNotClearOrTooLarge(string text, string code) =>
        Assert.Equal(code, Assert.Throws<RejectedException>(() => Read(text)).Code);

    [Fact]
    public void TakesAsManyColumnsAndRowsAsAllowed()
    {
        var file = Read("a,b,c\n1,2,3\n1,2,3\n1,2,3\n1,2,3\n\n");

        Assert.Equal((MostColumns, MostRows), (file.Header.Count, file.Lines.Count));
    }

    [Theory]
    [InlineData("code,name\nA,One\nB,\"Two", "rows.2")]
    [InlineData("code,name\nA,\"One\"x", "rows.1")]
    [InlineData("code,name\nA,O\"ne", "rows.1")]
    [InlineData("\"code,name", "rows.0")]
    public void ABrokenQuoteNamesItsRowOnly(string text, string row)
    {
        var refused = Assert.Throws<RejectedException>(() => Read(text));

        Assert.Equal("import.format", refused.Code);
        var error = Assert.Single(refused.Errors!);
        Assert.Equal(row, error.Key);
        Assert.Equal(["invalid"], error.Value);
    }

    [Theory]
    [InlineData(new byte[] { (byte)'a', (byte)'\n', 0xE4 })]
    [InlineData(new byte[] { (byte)'a', (byte)'\n', 0xC3, 0x28 })]
    [InlineData(new byte[] { 0xFF, 0xFE, (byte)'a', 0, (byte)'\n', 0 })]
    public void RefusesOtherEncodingsInsteadOfReplacingLetters(byte[] content) =>
        Assert.Equal(
            "import.encoding",
            Assert.Throws<RejectedException>(() => CsvFile.Read(content, MostColumns, MostRows)).Code);

    private static CsvFile Read(string text) => CsvFile.Read(Encoding.UTF8.GetBytes(text), MostColumns, MostRows);
}
