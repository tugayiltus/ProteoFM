using System.Text.Json;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>What a line of the sheet with the filters is about.</summary>
public enum ExportFilter
{
    CreatedAt,
    Records,
    From,
    To,
    Facility,
    Team,
    Person,
    WorkType,
    Status,
    Priority,
    Measure,
    Source,
    CallerDepartment,
    Search,
}

/// <summary>The words of the file with the lines of cost.</summary>
/// <param name="Columns">In the order of the cells. The last two are the amount and its currency.</param>
/// <param name="AmountWithoutLabour">The head of the amounts when labour was left out for the reader.</param>
public sealed record CostExportTexts(
    string Sheet, IReadOnlyList<string> Columns, string AmountWithoutLabour, IReadOnlyDictionary<CostFilterLine, string> Filters,
    IReadOnlyDictionary<CostKind, string> Kinds);

public enum CostFilterLine
{
    Asset,
    WorkOrder,
    Department,
    Kind,
    Currency,
}

/// <summary>The words of the files about the stock and the ledger.</summary>
/// <param name="Columns">In the order of the cells.</param>
/// <param name="LedgerColumns">In the order of the cells.</param>
public sealed record StockExportTexts(
    string Sheet, string LedgerSheet, IReadOnlyList<string> Columns, IReadOnlyList<string> LedgerColumns,
    IReadOnlyDictionary<StockFilterLine, string> Filters, IReadOnlyDictionary<StockMovementKind, string> Kinds,
    IReadOnlyDictionary<PartUnit, string> Units);

/// <summary>The filters that only the files about the stock know.</summary>
public enum StockFilterLine
{
    Part,
    Store,
    Bin,
    Kind,
    WorkOrder,
}

/// <summary>The words of an exported file in one language.</summary>
/// <param name="Columns">In the order of the cells.</param>
/// <param name="All">Stands for a filter that is not set.</param>
/// <param name="WorkTypes">The names of the kinds of the system.</param>
/// <param name="CallColumns">The columns of the call centre, in the order of the cells.</param>
/// <param name="Stock">The words of the files about the stock.</param>
/// <param name="Operations">The words of the files with the operation views.</param>
public sealed record ExportTexts(
    string Sheet, string FilterSheet, string Filter, string Value, string All, string Today,
    IReadOnlyList<string> Columns, IReadOnlyDictionary<ExportFilter, string> Filters,
    IReadOnlyDictionary<WorkMeasure, string> Measures, IReadOnlyDictionary<WorkOrderStatus, string> Statuses,
    IReadOnlyDictionary<WorkPriority, string> Priorities, IReadOnlyDictionary<string, string> WorkTypes,
    string CallSheet, IReadOnlyList<string> CallColumns, IReadOnlyDictionary<CallSource, string> Sources,
    StockExportTexts Stock, CostExportTexts Costs, OperationExportTexts Operations)
{
    private const string ResourceName = "ProteoFM.Modules.Reports.export-texts.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, ExportTexts> Languages { get; } = Load();

    private static Dictionary<string, ExportTexts> Load()
    {
        using var stream = typeof(ExportTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, ExportTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
