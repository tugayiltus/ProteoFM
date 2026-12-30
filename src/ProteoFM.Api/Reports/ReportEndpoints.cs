using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Reports;

/// <summary>Figures of the work: the start page, the activity, the report and its files.</summary>
internal static class ReportEndpoints
{

    public static void MapReports(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/work-orders/summary", ReadSummaryAsync).WithName("GetWorkOrderSummary");
        organization.MapGet("/activities", ListActivitiesAsync).WithName("ListActivities");
        organization.MapGet("/dashboard", ReadDashboardAsync).WithName("GetDashboard");
        organization.MapGet("/dashboard/overview", ReadOverviewAsync).WithName("GetWorkOverview");
        organization.MapGet("/reports/work-distribution", ReadDistributionAsync).WithName("GetWorkDistribution");
        organization.MapGet("/work-orders/week", ReadWeekAsync).WithName("GetWorkWeek");
        organization.MapGet("/reports/work-orders", ReadReportAsync).WithName("GetWorkOrderReport");
        organization.MapGet("/reports/work-orders/export", ExportAsync).WithName("ExportWorkOrderReport")
            .Produces<Stream>(StatusCodes.Status200OK, ReportExportService.CsvType, ReportExportService.XlsxType);
        organization.MapGet("/reports/inspections/weekly", ReadInspectionHistoryAsync).WithName("GetInspectionHistory");
        organization.MapGet("/report-catalogue", ListReportsAsync).WithName("ListReports");
        organization.MapGet("/report-catalogue/{reportId}", AskReportAsync).WithName("GetReport");
        organization.MapGet("/report-catalogue/{reportId}/export", ExportReportAsync).WithName("ExportReport")
            .Produces<Stream>(
                StatusCodes.Status200OK, ReportExportService.CsvType, ReportExportService.XlsxType, WorkOrderPdf.ContentType);
    }

    private static async Task<Ok<WorkOrderSummary>> ReadSummaryAsync(
        HttpContext http, DashboardService service, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? teamId = null, Guid? workTypeId = null, bool? today = null, DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await service.ReadSummaryAsync(
            http.GetSession(),
            new WorkOrderFilter(
                FacilityId: facilityId, TeamId: teamId, WorkTypeId: workTypeId,
                Period: WorkPeriod.Read(today, from, to)),
            cancellationToken));

    private static async Task<Ok<Page<ActivityItem>>> ListActivitiesAsync(
        HttpContext http, ActivityService service, CancellationToken cancellationToken, Guid? actorId = null,
        Guid? facilityId = null, bool? today = null, DateOnly? from = null, DateOnly? to = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), new ActivityFilter(actorId, facilityId, WorkPeriod.Read(today, from, to)),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Dashboard>> ReadDashboardAsync(
        HttpContext http, DashboardService service, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? today = null, DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await service.ReadAsync(
            http.GetSession(), facilityId, WorkPeriod.Read(today, from, to), cancellationToken));

    private static async Task<Ok<WorkOverview>> ReadOverviewAsync(
        HttpContext http, WorkOverviewService service, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? today = null, DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await service.ReadAsync(
            http.GetSession(), facilityId, WorkPeriod.Read(today, from, to), cancellationToken));

    private static async Task<Ok<WorkDistribution>> ReadDistributionAsync(
        HttpContext http, WorkOverviewService service, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? teamId = null, Guid? departmentId = null, Guid? workTypeId = null, bool? today = null,
        DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await service.ReadDistributionAsync(
            http.GetSession(),
            new WorkOrderFilter(
                FacilityId: facilityId, TeamId: teamId, DepartmentId: departmentId, WorkTypeId: workTypeId,
                Period: WorkPeriod.Read(today, from, to)),
            cancellationToken));

    private static async Task<Ok<IReadOnlyList<WorkDay>>> ReadWeekAsync(
        DateOnly from, HttpContext http, WorkOverviewService service, CancellationToken cancellationToken,
        WorkOrderGroup? group = null, Guid? facilityId = null, Guid? assetId = null, Guid? assigneeId = null,
        Guid? teamId = null, Guid? departmentId = null, Guid? categoryId = null, Guid? workTypeId = null)
    {
        QueryValues.Check(("group", group));
        return TypedResults.Ok(await service.ReadWeekAsync(
            http.GetSession(),
            new WorkOrderFilter(
                FacilityId: facilityId, AssetId: assetId, AssigneeId: assigneeId, TeamId: teamId,
                DepartmentId: departmentId, CategoryId: categoryId, WorkTypeId: workTypeId, Group: group),
            from, cancellationToken));
    }

    private static async Task<Ok<WorkOrderReport>> ReadReportAsync(
        HttpContext http, WorkOrderReportService service, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? teamId = null, Guid? assigneeId = null, Guid? workTypeId = null, WorkOrderStatus? status = null,
        WorkPriority? priority = null, WorkMeasure? measure = null, bool? today = null, DateOnly? from = null,
        DateOnly? to = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ReadAsync(
            http.GetSession(),
            FilterOf(facilityId, teamId, assigneeId, workTypeId, status, priority, measure, today, from, to),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<FileContentHttpResult> ExportAsync(
        ExportFormat format, HttpContext http, ReportExportService service, CancellationToken cancellationToken,
        string? language = null, Guid? facilityId = null, Guid? teamId = null, Guid? assigneeId = null,
        Guid? workTypeId = null, WorkOrderStatus? status = null, WorkPriority? priority = null,
        WorkMeasure? measure = null, bool? today = null, DateOnly? from = null, DateOnly? to = null)
    {
        QueryValues.Check(("format", format));
        var file = await service.ExportAsync(
            http.GetSession(),
            FilterOf(facilityId, teamId, assigneeId, workTypeId, status, priority, measure, today, from, to), format,
            language, cancellationToken);
        return http.Download(file);
    }

    /// <summary>Whole weeks, from the one with the first day to the one with the last day.</summary>
    private static async Task<Ok<InspectionHistory>> ReadInspectionHistoryAsync(
        HttpContext http, InspectionHistoryService service, CancellationToken cancellationToken, DateOnly? from = null,
        DateOnly? to = null, InspectionHistoryGrouping by = InspectionHistoryGrouping.Facility, Guid? facilityId = null,
        Guid? teamId = null, Guid? programId = null)
    {
        QueryValues.Check(("by", by));
        return TypedResults.Ok(await service.ReadAsync(
            http.GetSession(),
            new InspectionHistoryFilter(
                WorkPeriod.Read(false, from, to) ?? new WorkPeriod(null, null), by, facilityId, teamId, programId),
            cancellationToken));
    }

    private static async Task<Ok<IReadOnlyList<ReportItem>>> ListReportsAsync(
        HttpContext http, ReportService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ListAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<ReportResult>> AskReportAsync(
        string reportId, HttpContext http, ReportService service, CancellationToken cancellationToken, DateOnly? from = null,
        DateOnly? to = null, Guid? facilityId = null, Guid? teamId = null, Guid? assetId = null,
        ReportDimension? dimension = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("dimension", dimension));
        return TypedResults.Ok(await service.ReadAsync(
            http.GetSession(), reportId, new ReportFilter(from, to, facilityId, teamId, assetId), dimension,
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<FileContentHttpResult> ExportReportAsync(
        string reportId, ReportFormat format, HttpContext http, ReportFileService service,
        CancellationToken cancellationToken, string? language = null, DateOnly? from = null, DateOnly? to = null,
        Guid? facilityId = null, Guid? teamId = null, Guid? assetId = null)
    {
        QueryValues.Check(("format", format));
        return http.Download(await service.ExportAsync(
            http.GetSession(), reportId, new ReportFilter(from, to, facilityId, teamId, assetId), format, language,
            cancellationToken));
    }

    private static WorkOrderFilter FilterOf(
        Guid? facilityId, Guid? teamId, Guid? assigneeId, Guid? workTypeId, WorkOrderStatus? status,
        WorkPriority? priority, WorkMeasure? measure, bool? today, DateOnly? from, DateOnly? to)
    {
        QueryValues.Check(("status", status), ("priority", priority), ("measure", measure));
        return new WorkOrderFilter(
            Status: status, Priority: priority, FacilityId: facilityId, TeamId: teamId, AssigneeId: assigneeId,
            WorkTypeId: workTypeId, Measure: measure, Period: WorkPeriod.Read(today, from, to));
    }
}
