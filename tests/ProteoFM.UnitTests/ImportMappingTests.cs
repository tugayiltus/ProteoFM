using ProteoFM.Modules.Importing;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class ImportMappingTests
{
    private static readonly string[] Template = ["code", "name", "type", "parentCode"];

    [Fact]
    public void AHeaderThatIsAFieldNeedsNoChoice()
    {
        var mapping = ImportMapping.Create(ImportKind.Locations, [" CODE ", "Name", "type"], []);

        Assert.Equal(
            [new ImportCell("code", "A"), new ImportCell("name", "One")], mapping.Apply([" A ", "One", "  "]));
    }

    [Fact]
    public void APersonMapsOrLeavesOutEveryOtherHeader()
    {
        string[] header = ["Kennung", "name", "type", "Notiz"];

        var refused = Refuse(ImportKind.Locations, header);
        var mapping = ImportMapping.Create(
            ImportKind.Locations, header, [new("Kennung", "code"), new("Notiz", null)]);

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
    public void AnEmptyHeaderIsRefused() =>
        Assert.Equal(
            "required", Assert.Single(Refuse(ImportKind.Locations, ["code", "name", "type", " "])["columns.4"]));

    [Fact]
    public void OnlyAssetsHaveColumnsForAttributes()
    {
        string[] assets = ["code", "name", "locationCode", "categoryCode", "criticality", "attribute.power"];

        var cells = ImportMapping.Create(ImportKind.Assets, assets, []).Apply(["A", "One", "L", "C", "High", "5"]);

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
        var plain = ImportMapping.Create(ImportKind.Locations, Template, []);
        var chosen = ImportMapping.Create(
            ImportKind.Locations, ["a", "name", "type", "parentCode"], [new("a", "code")]);
        var shorter = ImportMapping.Create(ImportKind.Locations, Template, [new("parentCode", null)]);

        Assert.Equal(plain.Hash, chosen.Hash);
        Assert.NotEqual(plain.Hash, shorter.Hash);
    }

    private static IReadOnlyDictionary<string, string[]> Refuse(
        ImportKind kind, string[] header, params ColumnChoice[] choices)
    {
        var refused = Assert.Throws<RejectedException>(() => ImportMapping.Create(kind, header, choices));
        Assert.Equal("import.mapping", refused.Code);
        return refused.Errors!;
    }
}
