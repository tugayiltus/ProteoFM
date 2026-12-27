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

/// <param name="FileName">The name without the day and the ending.</param>
/// <param name="Filters">What the filters of the work do not say.</param>
internal sealed record ExportSheet(
    string FileName, string Name, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<IReadOnlyList<object?>> Filters);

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
        ActiveSession active, WorkOrderFilter filter, ExportFormat format, string? language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        var texts = ExportTexts.Languages[active.LanguageFor(language)];
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = await reports.QueryAsync(grants, active.UserId, filter, token);
            await RequireSizeAsync(rows, token);
            var found = await reports.ReadRowsAsync(rows, filter.Period, 0, LargestExport, token);
            var cells = found.Select(row => Cells(row, texts)).ToList();
            var scope = AccessRules.ScopeOf(grants, Permission.ViewReports)!;
            return await WriteAsync(
                active, scope, filter, new ExportSheet("work-orders", texts.Sheet, texts.Columns, cells, []), format,
                texts, token);
        }, cancellationToken);
    }

    /// <summary>Writes the rows and the filters behind them. Every export has the same shape by that.</summary>
    internal async Task<ExportedFile> WriteAsync(
        ActiveSession active, AccessScope scope, WorkOrderFilter filter, ExportSheet sheet, ExportFormat format,
        ExportTexts texts, CancellationToken cancellationToken)
    {
        var facility = await context.Facilities.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == filter.FacilityId, cancellationToken);
        if (facility is not null && !scope.Includes(facility.Id))
        {
            facility = null;
        }

        var zone = facility?.TimeZone ?? await context.Tenants.Where(row => row.Id == active.TenantId)
            .Select(row => row.TimeZone).SingleAsync(cancellationToken);
        var now = clock.GetUtcNow();
        var day = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone));
        var name = $"{sheet.FileName}-{day.ToString(DayFormat, CultureInfo.InvariantCulture)}";
        return format is ExportFormat.Csv
            ? new ExportedFile(CsvFile.Write(sheet.Columns, sheet.Rows), CsvType, $"{name}.csv")
            : new ExportedFile(
                XlsxFile.Write(
                [
                    new XlsxSheet(sheet.Name, sheet.Columns, sheet.Rows),
                    new XlsxSheet(
                        texts.FilterSheet, [texts.Filter, texts.Value],
                        [
                            .. await DescribeAsync(
                                scope, filter, facility?.Name, sheet.Rows.Count, now, texts, cancellationToken),
                            .. sheet.Filters,
                        ]),
                ]),
                XlsxType, $"{name}.xlsx");
    }

    /// <summary>Refuses more records than a file takes.</summary>
    internal static async Task RequireSizeAsync(IQueryable<WorkOrder> rows, CancellationToken cancellationToken)
    {
        if (await rows.Take(LargestExport + 1).CountAsync(cancellationToken) > LargestExport)
        {
            throw new RejectedException(RejectionKind.Mismatch, "report.export_too_large");
        }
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

    internal static string? NameOf(WorkTypeReference type, ExportTexts texts) =>
        type.Key is { } key ? texts.WorkTypes[key] : type.Name;

    /// <summary>
    /// Every filter with its value, so that a file says by itself what it covers. A name outside of the scope for reports
    /// stays an id, because anybody may write any id into the address.
    /// </summary>
    private async Task<IReadOnlyList<IReadOnlyList<object?>>> DescribeAsync(
        AccessScope scope, WorkOrderFilter filter, string? facility, int records, DateTimeOffset now,
        ExportTexts texts, CancellationToken cancellationToken)
    {
        var seesAll = scope.IsWholeOrganization;
        var sites = scope.FacilityIds ?? [];
        var team = await context.Teams
            .Where(row => row.Id == filter.TeamId && (seesAll || sites.Contains(row.FacilityId)))
            .Select(row => row.Name).SingleOrDefaultAsync(cancellationToken);

        // With this filter every record of the file names the person, so one record is enough to know the name.
        var person = filter.AssigneeId is { } assignee && (records > 0 || seesAll
            || await context.RoleAssignments.AnyAsync(
                grant => grant.MembershipId == assignee && grant.FacilityId != null
                    && sites.Contains(grant.FacilityId.Value),
                cancellationToken))
            ? (await people.ReadAsync([assignee], cancellationToken)).SingleOrDefault()?.Name
            : null;
        var type = await context.WorkTypes.Where(row => row.Id == filter.WorkTypeId)
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name)).SingleOrDefaultAsync(cancellationToken);

        // Without a name, the id shows that a filter was set.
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
