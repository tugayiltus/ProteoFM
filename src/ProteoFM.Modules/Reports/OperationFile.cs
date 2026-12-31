using System.Globalization;
using ProteoFM.Modules.Maintenance;

namespace ProteoFM.Modules.Reports;

/// <summary>What the files of the operation views say about their filters, besides what every file says.</summary>
public enum OperationFilterLine
{
    View,
    FromTime,
    ToTime,
    Department,
    Shift,
    Hour,
    ByPerson,
    HidesPersons,
    RepeatDays,
}

/// <summary>The words of the files with the operation views.</summary>
/// <param name="Views">The names by id. They are also the names of the sheets.</param>
/// <param name="TimeZone">The head of the column with the zone of the times.</param>
public sealed record OperationExportTexts(
    IReadOnlyDictionary<string, string> Views, IReadOnlyDictionary<OperationColumnId, string> Columns, string TimeZone,
    IReadOnlyDictionary<OperationGap, string> Gaps, IReadOnlyDictionary<MaintenanceStatus, string> MaintenanceStatuses,
    IReadOnlyDictionary<OperationTerm, string> Terms, IReadOnlyDictionary<OperationFilterLine, string> Filters, string Yes, string No);

/// <summary>Turns the answer of an operation view into the rows of a file. A cell without a value says why.</summary>
internal sealed class OperationFile(ExportTexts texts)
{
    private const string DayFormat = "yyyy-MM-dd";
    private const string TimeFormat = "HH:mm";

    /// <param name="department">The name of the department in the filter.</param>
    /// <param name="shift">The name of the shift in the filter.</param>
    public ExportSheet Write(
        OperationDefinition view, OperationQuestion question, OperationSheet sheet, string? department, string? shift,
        bool hidesPersons)
    {
        var words = texts.Operations;
        var columns = view.ColumnsOf(question.Filter);
        var hasTimes = columns.Any(column => column.Kind is OperationColumnKind.Time);
        string Said(bool isSo) => isSo ? words.Yes : words.No;
        string TimeOf(TimeOnly? time) => time?.ToString(TimeFormat, CultureInfo.InvariantCulture) ?? texts.All;
        return new ExportSheet(
            $"operations-{view.Id.ToLowerInvariant()}", words.Views[view.Id],
            [.. columns.Select(column => words.Columns[column.Id]), .. hasTimes ? [words.TimeZone] : Array.Empty<string>()],
            [
                .. sheet.Lines.ToList().Whole().Select(line => (IReadOnlyList<object?>)
                [
                    .. line.CellsOf(columns).Select(cell => Show(cell, line.TimeZone)),
                    .. hasTimes ? [line.TimeZone] : Array.Empty<object?>(),
                ]),
            ],
            [
                [words.Filters[OperationFilterLine.View], $"{view.Id} {words.Views[view.Id]}"],
                [words.Filters[OperationFilterLine.FromTime], TimeOf(question.Period.FromTime)],
                [words.Filters[OperationFilterLine.ToTime], TimeOf(question.Period.ToTime)],
                [words.Filters[OperationFilterLine.Department], department ?? texts.All],
                [words.Filters[OperationFilterLine.Shift], shift ?? texts.All],
                [words.Filters[OperationFilterLine.Hour], question.Filter.Hour is { } hour ? (object)hour : texts.All],
                [words.Filters[OperationFilterLine.ByPerson], Said(question.Filter.ByPerson)],
                [words.Filters[OperationFilterLine.HidesPersons], Said(hidesPersons)],
                .. sheet.RepeatDays is { } days
                    ? [[words.Filters[OperationFilterLine.RepeatDays], days]]
                    : Array.Empty<IReadOnlyList<object?>>(),
            ]);
    }

    private object? Show(OperationCell cell, string? timeZone) => cell switch
    {
        { Amounts: { } amounts } => AmountsOf(amounts, cell.Gap),
        { Gap: { } gap } => texts.Operations.Gaps[gap],
        { Text: { } text } => text,
        { WorkType: { } type } => ReportExportService.NameOf(type, texts),
        { Status: { } status } => texts.Statuses[status],
        { MaintenanceStatus: { } status } => texts.Operations.MaintenanceStatuses[status],
        { Priority: { } priority } => texts.Priorities[priority],
        { Term: { } term } => texts.Operations.Terms[term],
        { Unit: { } unit } => texts.Stock.Units[unit],
        { Value: { } value } => value,
        { Day: { } day } => day.ToString(DayFormat, CultureInfo.InvariantCulture),
        { At: { } at } => TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(timeZone!)).DateTime,
        _ => null,
    };

    /// <summary>The currencies stand next to each other, because they are never added up.</summary>
    private string AmountsOf(IReadOnlyList<OperationAmount> amounts, OperationGap? gap)
    {
        var known = string.Join(
            "; ", amounts.Select(row => string.Create(CultureInfo.InvariantCulture, $"{row.Amount:0.00} {row.Currency}")));
        return gap is { } reason ? $"{known} ({texts.Operations.Gaps[reason]})" : known;
    }
}
