using System.Text.Json;
using ProteoFM.Modules.FieldService;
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

/// <summary>The words of an exported file in one language.</summary>
/// <param name="Columns">In the order of the cells.</param>
/// <param name="All">Stands for a filter that is not set.</param>
/// <param name="WorkTypes">The names of the kinds of the system.</param>
/// <param name="CallColumns">The columns of the call centre, in the order of the cells.</param>
public sealed record ExportTexts(
    string Sheet, string FilterSheet, string Filter, string Value, string All, string Today,
    IReadOnlyList<string> Columns, IReadOnlyDictionary<ExportFilter, string> Filters,
    IReadOnlyDictionary<WorkMeasure, string> Measures, IReadOnlyDictionary<WorkOrderStatus, string> Statuses,
    IReadOnlyDictionary<WorkPriority, string> Priorities, IReadOnlyDictionary<string, string> WorkTypes,
    string CallSheet, IReadOnlyList<string> CallColumns, IReadOnlyDictionary<CallSource, string> Sources)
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
