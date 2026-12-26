using ProteoFM.Modules.Importing;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class ImportMappingTests
{
    private static readonly string[] Template = ["code", "name", "type", "parentCode"];

    [Fact]
    public void AHeaderThatIsAFieldNeedsNoChoice()
    {
        var mapping = ImportMapping.Create(ImportKind.Locations, File(" CODE ", "Name", "type"), []);

        Assert.Equal(
            [new ImportCell("code", "A"), new ImportCell("name", "One")], mapping.Apply([" A ", "One", "  "]));
    }

    [Fact]
    public void APersonMapsOrLeavesOutEveryOtherHeader()
    {
        string[] header = ["Kennung", "name", "type", "Notiz"];

        var refused = Refuse(ImportKind.Locations, header);
        var mapping = ImportMapping.Create(
            ImportKind.Locations, File(header), [new("Kennung", "code"), new("Notiz", null)]);

        Assert.Equal(["columns.1", "columns.4", "fields.code"], refused.Keys.Order());
        Assert.Equal("import.column_unknown", Assert.Single(refused["columns.1"]));
        Assert.Equal(
            ["code", "name", "type"], mapping.Apply(["A", "One", "Area", "secret"]).Select(cell => cell.Field));
    }

    [Fact]
    public void NothingIsGuessedFromASimilarHeader()
    {
        var errors = Refuse(ImportKind.Locations, ["code", "name", "type", "parent code"]);

        Assert.Equal(["columns.4"], errors.Keys);
    }

    [Theory]
    [InlineData("code", "Code")]
    [InlineData("other", "other")]
    public void TwoEqualHeadersAreRefused(string first, string second)
    {
        var errors = Refuse(ImportKind.Locations, ["name", "type", first, second]);

        Assert.Equal("import.column_duplicate", Assert.Single(errors["columns.3"]));
        Assert.Equal("import.column_duplicate", Assert.Single(errors["columns.4"]));
    }

    [Fact]
    public void TwoColumnsCannotStandForOneField()
    {
        var errors = Refuse(ImportKind.Locations, [.. Template, "Extra"], new ColumnChoice("Extra", "code"));

        Assert.Equal("import.column_duplicate", Assert.Single(errors["columns.5"]));
    }

    [Fact]
    public void AChoiceNeedsAHeaderOfTheFileAndAFieldOfTheKind()
    {
        Assert.Contains("mapping", Refuse(ImportKind.Locations, Template, new ColumnChoice("missing", "code")).Keys);
        Assert.Contains(
            "mapping",
            Refuse(ImportKind.Locations, Template, new("code", "code"), new("code", "name")).Keys);
        Assert.Contains(
            "columns.4", Refuse(ImportKind.Locations, Template, new ColumnChoice("parentCode", "email")).Keys);
    }

    [Fact]
    public void AnEmptyHeaderAboveAValueIsRefusedUntilItIsLeftOut()
    {
        string[] header = ["code", "name", "type", " "];
        var content = new CsvFile(header, [new(1, ["A", "One", "Area", " "]), new(2, ["B", "Two", "Area", "x"])]);

        var refused = Assert.Throws<RejectedException>(() => ImportMapping.Create(ImportKind.Locations, content, []));
        var mapping = ImportMapping.Create(ImportKind.Locations, content, [new("", null)]);

        Assert.Equal("required", Assert.Single(refused.Errors!["columns.4"]));
        Assert.Equal(["code", "name", "type"], mapping.Apply(content.Lines[1].Cells).Select(cell => cell.Field));
    }

    [Fact]
    public void EmptyColumnsOfASpreadsheetDoNotCount()
    {
        var content = new CsvFile(
            ["code", "name", "type", "", " "], [new(1, ["A", "One", "Area", "", "  "]), new(2, ["B", "Two"])]);

        var mapping = ImportMapping.Create(ImportKind.Locations, content, []);

        Assert.Equal(["code", "name", "type"], mapping.Apply(content.Lines[0].Cells).Select(cell => cell.Field));
    }

    /// <summary>A choice counts for the header as it is written, so two ways of writing it need two choices.</summary>
    [Theory]
    [InlineData("Note", "Note")]
    [InlineData("Note", "note")]
    public void EqualHeadersThatAreLeftOutDoNotCount(string first, string last)
    {
        string[] leftOut = [first, last];
        var mapping = ImportMapping.Create(
            ImportKind.Locations,
            File(first, "code", "name", "type", last),
            [.. leftOut.Distinct().Select(header => new ColumnChoice(header, null))]);

        Assert.Equal(
            ["code", "name", "type"], mapping.Apply(["x", "A", "One", "Area", "y"]).Select(cell => cell.Field));
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void TheKeyOfAnAttributeIsNotLongerThanAKeyCanBe(int length, bool isKnown)
    {
        string[] header =
            ["code", "name", "locationCode", "categoryCode", "criticality", $"attribute.{new string('k', length)}"];

        if (isKnown)
        {
            Assert.Equal(header[^1], ImportMapping.Create(ImportKind.Assets, File(header), []).Apply(header)[^1].Field);
        }
        else
        {
            Assert.Equal("import.column_unknown", Assert.Single(Refuse(ImportKind.Assets, header)["columns.6"]));
        }
    }

    [Fact]
    public void OnlyAssetsHaveColumnsForAttributes()
    {
        string[] assets = ["code", "name", "locationCode", "categoryCode", "criticality", "attribute.power"];

        var cells = ImportMapping.Create(ImportKind.Assets, File(assets), []).Apply(["A", "One", "L", "C", "High", "5"]);

        Assert.Equal("attribute.power", cells[^1].Field);
        Assert.Contains("columns.5", Refuse(ImportKind.Locations, [.. Template, "attribute.power"]).Keys);
        Assert.Contains("columns.7", Refuse(ImportKind.Assets, [.. assets, "attribute.=1+1"]).Keys);
    }

    [Fact]
    public void AFieldThatIsNeededHasAColumn() =>
        Assert.Equal(["fields.role"], Refuse(ImportKind.People, ["email"]).Keys);

    [Fact]
    public void TheHashDependsOnTheFieldsOnly()
    {
        var plain = ImportMapping.Create(ImportKind.Locations, File(Template), []);
        var chosen = ImportMapping.Create(
            ImportKind.Locations, File("a", "name", "type", "parentCode"), [new("a", "code")]);
        var shorter = ImportMapping.Create(ImportKind.Locations, File(Template), [new("parentCode", null)]);

        Assert.Equal(plain.Hash, chosen.Hash);
        Assert.NotEqual(plain.Hash, shorter.Hash);
    }

    /// <summary>One row with a value in every column.</summary>
    private static CsvFile File(params string[] header) => new(header, [new(1, [.. header.Select(_ => "x")])]);

    private static IReadOnlyDictionary<string, string[]> Refuse(
        ImportKind kind, string[] header, params ColumnChoice[] choices)
    {
        var refused = Assert.Throws<RejectedException>(() => ImportMapping.Create(kind, File(header), choices));
        Assert.Equal("import.mapping", refused.Code);
        return refused.Errors!;
    }
}
