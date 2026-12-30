using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Reports;

/// <summary>Reports that people get regularly, and the files behind their links.</summary>
internal static class ReportScheduleEndpoints
{
    private const string Schedules = "report-schedules";
    private const string Runs = "report-runs";

    public static void MapReportSchedules(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/report-schedules", ListAsync).WithName("ListReportSchedules");
        organization.MapPost("/report-schedules", CreateAsync).WithName("CreateReportSchedule");
        organization.MapGet("/report-schedules/recipients", ListRecipientsAsync).WithName("ListReportRecipients");
        organization.MapGet("/report-schedules/{id:guid}", ReadAsync).WithName("GetReportSchedule");
        organization.MapPut("/report-schedules/{id:guid}", UpdateAsync).WithName("UpdateReportSchedule");
        organization.MapPost("/report-schedules/{id:guid}/stop", StopAsync).WithName("StopReportSchedule");
        organization.MapGet("/report-runs", ListRunsAsync).WithName("ListReportRuns");
        organization.MapPost("/report-runs/{id:guid}/retry", RetryAsync).WithName("RetryReportRun");
        organization.MapPost("/report-runs/{id:guid}/cancel", CancelAsync).WithName("CancelReportRun");
        organization.MapGet("/report-runs/{id:guid}/file", DownloadAsync).WithName("DownloadReportRun")
            .Produces<Stream>(
                StatusCodes.Status200OK, ReportExportService.CsvType, ReportExportService.XlsxType, WorkOrderPdf.ContentType);
    }

    private static async Task<Ok<Page<ReportScheduleItem>>> ListAsync(
        HttpContext http, ReportScheduleService service, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<ReportScheduleItem>> ReadAsync(
        Guid id, HttpContext http, ReportScheduleService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<IReadOnlyList<ReportRecipientOption>>> ListRecipientsAsync(
        string reportId, HttpContext http, ReportScheduleService service, CancellationToken cancellationToken,
        Guid? facilityId = null) =>
        TypedResults.Ok(await service.ListRecipientsAsync(http.GetSession(), reportId, facilityId, cancellationToken));

    private static async Task<Created<ReportScheduleItem>> CreateAsync(
        ReportSchedulePlan plan, HttpContext http, ReportScheduleService service, CancellationToken cancellationToken)
    {
        var collection = Collection(http, Schedules);
        var created = await service.CreateAsync(
            http.GetSession(), plan, WriteKeys.Read(http.Request, "CreateReportSchedule", plan), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<ReportScheduleItem>> UpdateAsync(
        Guid id, ReportScheduleChange change, HttpContext http, ReportScheduleService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateReportSchedule:{id}", change),
            Collection(http, Schedules), cancellationToken));

    private static async Task<Ok<ReportScheduleItem>> StopAsync(
        Guid id, RecordVersion seen, HttpContext http, ReportScheduleService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.StopAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"StopReportSchedule:{id}", seen),
            Collection(http, Schedules), cancellationToken));

    private static async Task<Ok<Page<ReportRunItem>>> ListRunsAsync(
        HttpContext http, ReportRunService service, CancellationToken cancellationToken, Guid? scheduleId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), scheduleId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<ReportRunItem>> RetryAsync(
        Guid id, RecordVersion seen, HttpContext http, ReportRunService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RetryAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"RetryReportRun:{id}", seen),
            Collection(http, Runs), cancellationToken));

    private static async Task<Ok<ReportRunItem>> CancelAsync(
        Guid id, RecordVersion seen, HttpContext http, ReportRunService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CancelAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"CancelReportRun:{id}", seen),
            Collection(http, Runs), cancellationToken));

    private static async Task<IResult> DownloadAsync(
        Guid id, HttpContext http, ReportRunService service, CancellationToken cancellationToken, string? language = null) =>
        http.Download(await service.DownloadAsync(http.GetSession(), id, language, cancellationToken));

    private static string Collection(HttpContext http, string name) => $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";
}
