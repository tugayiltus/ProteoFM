using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

public enum ExportFormat
{
    Csv,
    Xlsx,
}

public sealed record ExportedFile(byte[] Content, string ContentType, string Name);

/// <summary>Writes the records of a report into a file. It reads the same query as the report.</summary>
public sealed class ReportExportService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReportService reports, PersonDirectory people,
    TimeProvider clock)
{
    public const int LargestExport = 10_000;
    public const string CsvType = "text/csv";
    public const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string DayFormat = "yyyy-MM-dd";

    public Task<ExportedFile> ExportAsync(
        ActiveSession active, WorkOrderFilter filter, ExportFormat format, string language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(language);
        if (!ExportTexts.Languages.TryGetValue(language, out var texts))
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed")
            {
                Errors = new Dictionary<string, string[]> { ["language"] = ["not_supported"] },
            };
        }

        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = await reports.QueryAsync(grants, active.UserId, filter, token);
            if (await rows.Take(LargestExport + 1).CountAsync(token) > LargestExport)
            {
                throw new RejectedException(RejectionKind.Mismatch, "report.export_too_large");
            }

            var found = await reports.ReadRowsAsync(rows, filter.Period, 0, LargestExport, token);
            var cells = found.Select(row => Cells(row, texts)).ToList();
            var now = clock.GetUtcNow();
            var name = $"work-orders-{now.ToString(DayFormat, CultureInfo.InvariantCulture)}";
            return format is ExportFormat.Csv
                ? new ExportedFile(CsvFile.Write(texts.Columns, cells), CsvType, $"{name}.csv")
                : new ExportedFile(
                    XlsxFile.Write(
                    [
                        new XlsxSheet(texts.Sheet, texts.Columns, cells),
                        new XlsxSheet(
                            texts.FilterSheet, [texts.Filter, texts.Value],
                            await DescribeAsync(filter, found.Count, now, texts, token)),
                    ]),
                    XlsxType, $"{name}.xlsx");
        }, cancellationToken);
    }

    private static IReadOnlyList<object?> Cells(WorkOrderReportRow row, ExportTexts texts)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(row.TimeZone);
        DateTime? Local(DateTimeOffset? time) =>
            time is { } known ? TimeZoneInfo.ConvertTime(known, zone).DateTime : null;
        return
        [
            row.Number, texts.Statuses[row.Status], texts.Priorities[row.Priority], NameOf(row.WorkType, texts),
            row.Title, row.FacilityName, row.QueueName, row.AssigneeName, row.TimeZone, Local(row.CreatedAt),
            Local(row.DueAt), Local(row.SubmittedAt), Local(row.ClosedAt), Local(row.CancelledAt), row.WorkMinutes,
        ];
    }

    private static string? NameOf(WorkTypeReference type, ExportTexts texts) =>
        type.Key is { } key ? texts.WorkTypes[key] : type.Name;

    /// <summary>Every filter with its value, so that a file says by itself what it covers.</summary>
    private async Task<IReadOnlyList<IReadOnlyList<object?>>> DescribeAsync(
        WorkOrderFilter filter, int records, DateTimeOffset now, ExportTexts texts, CancellationToken cancellationToken)
    {
        var facility = await context.Facilities.Where(row => row.Id == filter.FacilityId).Select(row => row.Name)
            .SingleOrDefaultAsync(cancellationToken);
        var team = await context.Teams.Where(row => row.Id == filter.TeamId).Select(row => row.Name)
            .SingleOrDefaultAsync(cancellationToken);
        var person = filter.AssigneeId is { } assignee
            ? (await people.ReadAsync([assignee], cancellationToken)).SingleOrDefault()?.Name
            : null;
        var type = await context.WorkTypes.Where(row => row.Id == filter.WorkTypeId)
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name)).SingleOrDefaultAsync(cancellationToken);

        // An unknown record leaves the file empty. Its id shows that a filter was set.
        string Named(Guid? id, string? name) => id is null ? texts.All : name ?? id.Value.ToString();
        string Day(DateOnly? day) => filter.Period is { IsToday: true } ? texts.Today
            : day?.ToString(DayFormat, CultureInfo.InvariantCulture) ?? texts.All;
        return
        [
            [texts.Filters[ExportFilter.CreatedAt], now.UtcDateTime],
            [texts.Filters[ExportFilter.Records], records],
            [texts.Filters[ExportFilter.From], Day(filter.Period?.From)],
            [texts.Filters[ExportFilter.To], Day(filter.Period?.To)],
            [texts.Filters[ExportFilter.Facility], Named(filter.FacilityId, facility)],
            [texts.Filters[ExportFilter.Team], Named(filter.TeamId, team)],
            [texts.Filters[ExportFilter.Person], Named(filter.AssigneeId, person)],
            [texts.Filters[ExportFilter.WorkType], Named(filter.WorkTypeId, type is null ? null : NameOf(type, texts))],
            [texts.Filters[ExportFilter.Status], filter.Status is { } status ? texts.Statuses[status] : texts.All],
            [texts.Filters[ExportFilter.Priority],
                filter.Priority is { } priority ? texts.Priorities[priority] : texts.All],
            [texts.Filters[ExportFilter.Measure], filter.Measure is { } measure ? texts.Measures[measure] : texts.All],
        ];
    }
}
