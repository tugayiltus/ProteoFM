using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Api.FieldService;

/// <summary>Calls, visits and the day of a site (ADR-0056). The id of a call is the id of its work order.</summary>
internal static class FieldServiceEndpoints
{
    public static void MapFieldService(this IEndpointRouteBuilder organization)
    {
        var calls = organization.MapGroup("/service-calls");
        calls.MapGet("/", ListCallsAsync).WithName("ListServiceCalls");
        calls.MapPost("/", TakeCallAsync).WithName("CreateServiceCall");
        calls.MapGet("/export", ExportAsync).WithName("ExportServiceCalls")
            .Produces<Stream>(StatusCodes.Status200OK, ReportExportService.CsvType, ReportExportService.XlsxType);
        calls.MapGet("/{id:guid}", ReadCallAsync).WithName("GetServiceCall");
        calls.MapPost("/{id:guid}/reassign", ReassignAsync).WithName("ReassignServiceCall");
        calls.MapPost("/{id:guid}/hold", HoldAsync).WithName("HoldServiceCall");
        calls.MapPost("/{id:guid}/continue", ContinueAsync).WithName("ContinueServiceCall");

        organization.MapGet("/work-orders/{id:guid}/visit-candidates", ListCandidatesAsync)
            .WithName("ListVisitCandidates");
        organization.MapGet("/work-orders/{id:guid}/visits", ListVisitsAsync).WithName("ListWorkOrderVisits");
        organization.MapGet("/field-day", ReadDayAsync).WithName("GetFieldDay");

        var visits = organization.MapGroup("/visits");
        visits.MapPost("/", PlanVisitAsync).WithName("CreateVisit");
        visits.MapGet("/mine", ListOwnVisitsAsync).WithName("ListOwnVisits");
        visits.MapGet("/{id:guid}", ReadVisitAsync).WithName("GetVisit");
        visits.MapPost("/{id:guid}/arrive", ArriveAsync).WithName("ArriveAtVisit");
        visits.MapPost("/{id:guid}/finish", FinishAsync).WithName("FinishVisit");
        visits.MapPost("/{id:guid}/close", CloseVisitAsync).WithName("CloseVisit");
    }

    private static async Task<Ok<Page<ServiceCallItem>>> ListCallsAsync(
        HttpContext http, CallList list, CancellationToken cancellationToken, Guid? facilityId = null,
        CallSource? source = null, WorkOrderStatus? status = null, WorkPriority? priority = null, Guid? teamId = null,
        Guid? callerDepartmentId = null, Guid? assigneeId = null, Guid? workTypeId = null, WorkMeasure? measure = null,
        string? search = null, bool? today = null, DateOnly? from = null, DateOnly? to = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await list.ListAsync(
            http.GetSession(),
            FilterOf(
                facilityId, source, status, priority, teamId, callerDepartmentId, assigneeId, workTypeId, measure,
                search, today, from, to),
            new PageRequest(page, pageSize), cancellationToken));

    /// <summary>Never kept by the browser, so every download asks for the rights again.</summary>
    private static async Task<FileContentHttpResult> ExportAsync(
        ExportFormat format, HttpContext http, CallExportService service, CancellationToken cancellationToken,
        string? language = null, Guid? facilityId = null, CallSource? source = null, WorkOrderStatus? status = null,
        WorkPriority? priority = null, Guid? teamId = null, Guid? callerDepartmentId = null, Guid? assigneeId = null,
        Guid? workTypeId = null, WorkMeasure? measure = null, string? search = null, bool? today = null,
        DateOnly? from = null, DateOnly? to = null)
    {
        QueryValues.Check(("format", format));
        var file = await service.ExportAsync(
            http.GetSession(),
            FilterOf(
                facilityId, source, status, priority, teamId, callerDepartmentId, assigneeId, workTypeId, measure,
                search, today, from, to),
            format, language, cancellationToken);
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(file.Content, file.ContentType, file.Name);
    }

    private static CallFilter FilterOf(
        Guid? facilityId, CallSource? source, WorkOrderStatus? status, WorkPriority? priority, Guid? teamId,
        Guid? callerDepartmentId, Guid? assigneeId, Guid? workTypeId, WorkMeasure? measure, string? search,
        bool? today, DateOnly? from, DateOnly? to)
    {
        QueryValues.Check(("source", source), ("status", status), ("priority", priority), ("measure", measure));
        return new CallFilter(
            new WorkOrderFilter(
                Search: search, Status: status, Priority: priority, FacilityId: facilityId, TeamId: teamId,
                AssigneeId: assigneeId, WorkTypeId: workTypeId, Measure: measure,
                Period: WorkPeriod.Read(today, from, to)),
            source, callerDepartmentId);
    }

    private static async Task<Created<ServiceCallDetails>> TakeCallAsync(
        NewServiceCall call, HttpContext http, ServiceCallService service, CancellationToken cancellationToken)
    {
        var item = await service.TakeAsync(
            http.GetSession(), call, WriteKeys.Read(http.Request, "CreateServiceCall", call), Calls(http),
            cancellationToken);
        return TypedResults.Created($"{Calls(http)}/{item.Work.Id}", item);
    }

    private static async Task<Ok<ServiceCallDetails>> ReadCallAsync(
        Guid id, HttpContext http, ServiceCallService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<ServiceCallDetails>> ReassignAsync(
        Guid id, CallReassignment change, HttpContext http, ServiceCallService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReassignAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ReassignServiceCall:{id}", change),
            $"{Calls(http)}/{id}", cancellationToken));

    private static async Task<Ok<ServiceCallDetails>> HoldAsync(
        Guid id, WorkOrderHold hold, HttpContext http, ServiceCallService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.HoldAsync(
            http.GetSession(), id, hold, WriteKeys.Read(http.Request, $"HoldServiceCall:{id}", hold),
            $"{Calls(http)}/{id}", cancellationToken));

    private static async Task<Ok<ServiceCallDetails>> ContinueAsync(
        Guid id, WorkOrderStep step, HttpContext http, ServiceCallService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ContinueAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"ContinueServiceCall:{id}", step),
            $"{Calls(http)}/{id}", cancellationToken));

    private static async Task<Ok<IReadOnlyList<VisitCandidate>>> ListCandidatesAsync(
        Guid id, HttpContext http, VisitCandidates candidates, CancellationToken cancellationToken,
        int? minutes = null) =>
        TypedResults.Ok(await candidates.ListAsync(http.GetSession(), id, minutes, cancellationToken));

    private static async Task<Ok<IReadOnlyList<VisitItem>>> ListVisitsAsync(
        Guid id, HttpContext http, VisitReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ListForWorkAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<FieldDay>> ReadDayAsync(
        Guid facilityId, HttpContext http, FieldDayReader reader, CancellationToken cancellationToken,
        Guid? teamId = null, Guid? departmentId = null, string? search = null, DateOnly? on = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await reader.ReadAsync(
            http.GetSession(), new(facilityId, teamId, departmentId, search, on), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Created<VisitItem>> PlanVisitAsync(
        NewBooking visit, HttpContext http, VisitService service, CancellationToken cancellationToken)
    {
        var item = await service.PlanAsync(
            http.GetSession(), visit, WriteKeys.Read(http.Request, "CreateVisit", visit), Visits(http),
            cancellationToken);
        return TypedResults.Created($"{Visits(http)}/{item.Id}", item);
    }

    private static async Task<Ok<Page<VisitItem>>> ListOwnVisitsAsync(
        HttpContext http, VisitReader reader, CancellationToken cancellationToken, VisitView view = VisitView.Open,
        int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("view", view));
        return TypedResults.Ok(await reader.ListOwnAsync(
            http.GetSession(), view, new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<VisitItem>> ReadVisitAsync(
        Guid id, HttpContext http, VisitReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<VisitItem>> ArriveAsync(
        Guid id, VisitArrival arrival, HttpContext http, VisitService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ArriveAsync(
            http.GetSession(), id, arrival, WriteKeys.Read(http.Request, $"ArriveAtVisit:{id}", arrival),
            $"{Visits(http)}/{id}", cancellationToken));

    private static async Task<Ok<VisitItem>> FinishAsync(
        Guid id, VisitEnd end, HttpContext http, VisitService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.FinishAsync(
            http.GetSession(), id, end, WriteKeys.Read(http.Request, $"FinishVisit:{id}", end),
            $"{Visits(http)}/{id}", cancellationToken));

    private static async Task<Ok<VisitItem>> CloseVisitAsync(
        Guid id, VisitClosure closure, HttpContext http, VisitService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CloseAsync(
            http.GetSession(), id, closure, WriteKeys.Read(http.Request, $"CloseVisit:{id}", closure),
            $"{Visits(http)}/{id}", cancellationToken));

    private static string Calls(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/service-calls";

    private static string Visits(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/visits";
}
