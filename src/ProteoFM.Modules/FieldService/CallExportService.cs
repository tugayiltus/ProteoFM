using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Modules.FieldService;

/// <summary>
/// Writes the list of the call centre into a file, with the same filters. A telephone number is never part of it. Who
/// exports needs the right for reports at the site too, as for every other export.
/// </summary>
public sealed class CallExportService(
    ProteoDbContext context, OrganizationAccess access, CallList calls, ReportExportService exports)
{
    private const string PlaceSeparator = " / ";

    public Task<ExportedFile> ExportAsync(
        ActiveSession active, CallFilter filter, ExportFormat format, string? language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        var texts = ExportTexts.Languages[active.LanguageFor(language)];
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewReports)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var rows = await calls.QueryAsync(grants, active.UserId, filter, token);
            if (scope.FacilityIds is { } sites)
            {
                rows = rows.Where(row => sites.Contains(row.FacilityId));
            }

            await ReportExportService.RequireSizeAsync(rows, token);
            var found = await calls.ReadAsync(rows, 0, ReportExportService.LargestExport, token);
            var siteNames = await context.Facilities.ToDictionaryAsync(row => row.Id, row => row.Name, token);
            var department = await context.Departments.Where(row => row.Id == filter.CallerDepartmentId)
                .Select(row => row.Name).SingleOrDefaultAsync(token);
            IReadOnlyList<IReadOnlyList<object?>> lines =
            [
                [texts.Filters[ExportFilter.Source],
                    filter.Source is { } source ? texts.Sources[source] : texts.All],
                [texts.Filters[ExportFilter.CallerDepartment],
                    filter.CallerDepartmentId is { } id ? department ?? id.ToString() : texts.All],
                [texts.Filters[ExportFilter.Search],
                    string.IsNullOrWhiteSpace(filter.Work.Search) ? texts.All : filter.Work.Search.Trim()],
            ];
            return await exports.WriteAsync(
                active, scope, filter.Work,
                new ExportSheet(
                    "calls", texts.CallSheet, texts.CallColumns,
                    [.. found.Select(row => Cells(row, siteNames[row.Work.FacilityId], texts))], lines),
                format, texts, token);
        }, cancellationToken);
    }

    private static IReadOnlyList<object?> Cells(ServiceCallItem row, string site, ExportTexts texts)
    {
        var work = row.Work;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(work.TimeZone);
        DateTime? Local(DateTimeOffset? time) =>
            time is { } known ? TimeZoneInfo.ConvertTime(known, zone).DateTime : null;
        return
        [
            work.Number, texts.Sources[row.Source], texts.Statuses[work.Status], texts.Priorities[work.Priority],
            ReportExportService.NameOf(row.WorkType, texts), work.Title, site,
            string.Join(PlaceSeparator, work.Place), work.QueueName,
            work.AssigneeName, row.OpenedByName, row.CallerDepartment, row.CallerName, row.DocumentNumber,
            work.TimeZone, Local(work.CreatedAt), Local(work.DueAt), row.LateMinutes,
        ];
    }
}
