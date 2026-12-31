using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Reports;

/// <summary>Writes the lines of cost into a file, from the same query as the list. It holds no sum over currencies.</summary>
public sealed class CostExportService(
    ProteoDbContext context, OrganizationAccess access, CostReader costs, TimeProvider clock)
{
    private const string DayFormat = "yyyy-MM-dd";

    public Task<ExportedFile> ExportAsync(
        ActiveSession active, CostFilter filter, ExportFormat format, string? language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        var texts = ExportTexts.Languages[active.LanguageFor(language)];
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var (rows, leftOut) = costs.Find(grants, active.UserId, filter);
            if (await rows.Take(ReportExportService.LargestExport + 1).CountAsync(token) > ReportExportService.LargestExport)
            {
                throw new RejectedException(RejectionKind.Mismatch, "report.export_too_large");
            }

            var sites = await context.Facilities.ToDictionaryAsync(row => row.Id, row => row.Name, token);
            var lines = await costs.ReadAsync(rows, grants, 0, ReportExportService.LargestExport, token);
            // The head of the amounts says it, because a CSV file has no other place that travels with the sums.
            IReadOnlyList<string> columns = await leftOut.AnyAsync(token)
                ? [.. texts.Costs.Columns.SkipLast(2), texts.Costs.AmountWithoutLabour, texts.Costs.Columns[^1]]
                : texts.Costs.Columns;
            var sheet = new XlsxSheet(
                texts.Costs.Sheet, columns,
                lines.ConvertAll(row => (IReadOnlyList<object?>)
                [
                    Day(row.CostOn), texts.Costs.Kinds[row.Kind], sites[row.FacilityId], row.DepartmentName, row.AssetName,
                    row.WorkOrderNumber, row.PartName ?? row.VendorName, row.Description, row.Minutes, row.Quantity,
                    row.UnitPrice, row.Amount, row.Currency,
                ]));
            var now = clock.GetUtcNow().UtcDateTime;
            var name = $"costs-{now.ToString(DayFormat, CultureInfo.InvariantCulture)}";
            return format is ExportFormat.Csv
                ? new ExportedFile(CsvFile.Write(sheet.Headers, sheet.Rows), ReportExportService.CsvType, $"{name}.csv")
                : new ExportedFile(
                    XlsxFile.Write(
                        [sheet, new XlsxSheet(
                            texts.FilterSheet, [texts.Filter, texts.Value],
                            await DescribeAsync(filter, sites, lines, texts, now, token))]),
                    ReportExportService.XlsxType, $"{name}.xlsx");
        }, cancellationToken);
    }

    /// <summary>Every filter with its value. A name comes only from a site of the person or from a line in the file.</summary>
    private async Task<List<IReadOnlyList<object?>>> DescribeAsync(
        CostFilter filter, Dictionary<Guid, string> sites, List<CostItem> lines, ExportTexts texts, DateTime now,
        CancellationToken cancellationToken)
    {
        var department = await context.Departments.Where(row => row.Id == filter.DepartmentId).Select(row => row.Name)
            .SingleOrDefaultAsync(cancellationToken);
        return
        [
            [texts.Filters[ExportFilter.CreatedAt], now],
            [texts.Filters[ExportFilter.Records], lines.Count],
            [texts.Filters[ExportFilter.Facility],
                Named(filter.FacilityId, filter.FacilityId is { } id ? sites.GetValueOrDefault(id) : null)],
            [texts.Costs.Filters[CostFilterLine.Asset], Named(filter.AssetId, lines.FirstOrDefault()?.AssetName)],
            [texts.Costs.Filters[CostFilterLine.WorkOrder],
                Named(filter.WorkOrderId, lines.FirstOrDefault()?.WorkOrderNumber)],
            [texts.Costs.Filters[CostFilterLine.Department], Named(filter.DepartmentId, department)],
            [texts.Costs.Filters[CostFilterLine.Kind],
                filter.Kind is { } kind ? texts.Costs.Kinds[kind] : texts.All],
            [texts.Costs.Filters[CostFilterLine.Currency], filter.Currency ?? texts.All],
            [texts.Filters[ExportFilter.From], filter.Period?.From is { } from ? Day(from) : texts.All],
            [texts.Filters[ExportFilter.To], filter.Period?.To is { } to ? Day(to) : texts.All],
        ];

        string Named(Guid? id, string? name) => id is null ? texts.All : name ?? id.Value.ToString();
    }

    private static string Day(DateOnly day) => day.ToString(DayFormat, CultureInfo.InvariantCulture);
}
