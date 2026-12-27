using ProteoFM.Modules.Costs;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class ExportTextsTests
{
    private const int ColumnCount = 15;
    private const int CallColumnCount = 18;
    private const int StockColumnCount = 11;
    private const int LedgerColumnCount = 16;
    private const int CostColumnCount = 13;
    private const int LongestSheetName = 31;

    public static TheoryData<string> Languages => ["en", "tr", "de", "fr", "es"];

    [Fact]
    public void ThereAreTextsForTheLanguagesOfTheInterface()
    {
        Assert.Equal(5, ExportTexts.Languages.Count);
        Assert.All(ExportTexts.Languages.Keys, language => Assert.True(Modules.Platform.Languages.IsSupported(language)));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryValueHasAName(string language)
    {
        var texts = ExportTexts.Languages[language];

        Assert.Equal(ColumnCount, texts.Columns.Count);
        Assert.Equal(CallColumnCount, texts.CallColumns.Count);
        Assert.Equal(Enum.GetValues<CallSource>(), texts.Sources.Keys.Order());
        Assert.Equal(Enum.GetValues<ExportFilter>(), texts.Filters.Keys.Order());
        Assert.Equal(Enum.GetValues<WorkMeasure>(), texts.Measures.Keys.Order());
        Assert.Equal(Enum.GetValues<WorkOrderStatus>(), texts.Statuses.Keys.Order());
        Assert.Equal(Enum.GetValues<WorkPriority>(), texts.Priorities.Keys.Order());
        Assert.Equal(WorkType.SystemKeys.Order(), texts.WorkTypes.Keys.Order());
        Assert.All(
            [.. texts.Columns, .. texts.Filters.Values, .. texts.Measures.Values, .. texts.Statuses.Values,
                .. texts.Priorities.Values, .. texts.WorkTypes.Values, .. texts.CallColumns, .. texts.Sources.Values,
                texts.Filter, texts.Value, texts.All, texts.Today],
            text => Assert.False(string.IsNullOrWhiteSpace(text)));
        Assert.All(
            [texts.Sheet, texts.FilterSheet, texts.CallSheet], name => Assert.InRange(name.Length, 1, LongestSheetName));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryValueOfTheStockHasAName(string language)
    {
        var texts = ExportTexts.Languages[language].Stock;

        Assert.Equal((StockColumnCount, LedgerColumnCount), (texts.Columns.Count, texts.LedgerColumns.Count));
        Assert.Equal(Enum.GetValues<StockFilterLine>(), texts.Filters.Keys.Order());
        Assert.Equal(Enum.GetValues<StockMovementKind>(), texts.Kinds.Keys.Order());
        Assert.Equal(Enum.GetValues<PartUnit>(), texts.Units.Keys.Order());
        Assert.All(
            [.. texts.Columns, .. texts.LedgerColumns, .. texts.Filters.Values, .. texts.Kinds.Values, .. texts.Units.Values],
            text => Assert.False(string.IsNullOrWhiteSpace(text)));
        Assert.All([texts.Sheet, texts.LedgerSheet], name => Assert.InRange(name.Length, 1, LongestSheetName));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryValueOfTheCostHasAName(string language)
    {
        var texts = ExportTexts.Languages[language].Costs;

        Assert.Equal(CostColumnCount, texts.Columns.Count);
        Assert.Equal(Enum.GetValues<CostFilterLine>(), texts.Filters.Keys.Order());
        Assert.Equal(Enum.GetValues<CostKind>(), texts.Kinds.Keys.Order());
        Assert.All(
            [.. texts.Columns, .. texts.Filters.Values, .. texts.Kinds.Values, texts.AmountWithoutLabour],
            text => Assert.False(string.IsNullOrWhiteSpace(text)));
        Assert.InRange(texts.Sheet.Length, 1, LongestSheetName);
    }
}
