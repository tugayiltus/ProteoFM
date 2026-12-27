using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Api.EnvironmentDuties;

/// <summary>What an organization has to measure for the environment, its limits, its documents and the evidence.</summary>
internal static class EnvironmentEndpoints
{
    public static void MapEnvironmentObligations(this IEndpointRouteBuilder organization)
    {
        var obligations = organization.MapGroup("/environment-obligations");
        obligations.MapGet("", ListAsync).WithName("ListEnvironmentObligations");
        obligations.MapPost("", CreateAsync).WithName("CreateEnvironmentObligation");
        obligations.MapGet("/{id:guid}", GetAsync).WithName("GetEnvironmentObligation");
        obligations.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateEnvironmentObligation");
        obligations.MapGet("/{id:guid}/periods", ListPeriodsAsync).WithName("ListEnvironmentPeriods");
        obligations.MapPost("/{id:guid}/periods/{firstDay}/record", RecordAsync).WithName("RecordEnvironmentPeriod");
        obligations.MapPost("/{id:guid}/thresholds", AddThresholdAsync).WithName("AddEnvironmentThreshold");
        obligations.MapPost("/{id:guid}/thresholds/{thresholdId:guid}/approve", ApproveAsync)
            .WithName("ApproveEnvironmentThreshold");
        obligations.MapPost("/{id:guid}/thresholds/{thresholdId:guid}/refuse", RefuseAsync)
            .WithName("RefuseEnvironmentThreshold");
        obligations.MapPost("/{id:guid}/documents", AddDocumentAsync).WithName("AddEnvironmentDocument");
        organization.MapGet("/environment-evidence", ExportAsync).WithName("ExportEnvironmentEvidence")
            .Produces<Stream>(StatusCodes.Status200OK, ReportExportService.XlsxType);
    }

    private static string Collection(HttpContext http, string name) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";

    private static string ObligationAt(HttpContext http, Guid id) =>
        $"{Collection(http, "environment-obligations")}/{id}";

    private static async Task<Ok<Page<EnvironmentObligationItem>>> ListAsync(
        HttpContext http, EnvironmentReader obligations, CancellationToken cancellationToken, Guid? facilityId = null,
        EnvironmentMedium? medium = null, bool? hasMissing = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("medium", medium));
        return TypedResults.Ok(await obligations.ListAsync(
            http.GetSession(), new EnvironmentObligationFilter(facilityId, medium, hasMissing),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<EnvironmentObligationDetails>> CreateAsync(
        NewEnvironmentObligation request, HttpContext http, EnvironmentService obligations,
        CancellationToken cancellationToken)
    {
        var collection = Collection(http, "environment-obligations");
        var created = await obligations.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateEnvironmentObligation", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Item.Id}", created);
    }

    private static async Task<Ok<EnvironmentObligationDetails>> GetAsync(
        Guid id, HttpContext http, EnvironmentReader obligations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await obligations.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<EnvironmentObligationDetails>> UpdateAsync(
        Guid id, EnvironmentObligationChange change, HttpContext http, EnvironmentService obligations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await obligations.UpdateAsync(http.GetSession(), id, change, cancellationToken));

    private static async Task<Ok<Page<EnvironmentPeriodItem>>> ListPeriodsAsync(
        Guid id, HttpContext http, EnvironmentReader obligations, CancellationToken cancellationToken,
        EnvironmentPeriodState? state = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await obligations.ListPeriodsAsync(
            http.GetSession(), id, state, new PageRequest(page, pageSize), cancellationToken));
    }

    /// <summary>Opens the form of the period. The value counts when the form is handed in.</summary>
    private static async Task<Created<InspectionDetails>> RecordAsync(
        Guid id, DateOnly firstDay, HttpContext http, EnvironmentRecorder recorder, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "inspections");
        var created = await recorder.OpenAsync(
            http.GetSession(), id, firstDay,
            WriteKeys.Read(http.Request, $"RecordEnvironmentPeriod:{id}", firstDay), collection, cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<EnvironmentObligationDetails>> AddThresholdAsync(
        Guid id, NewEnvironmentThreshold request, HttpContext http, EnvironmentService obligations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await obligations.AddThresholdAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"AddEnvironmentThreshold:{id}", request),
            ObligationAt(http, id), cancellationToken));

    private static async Task<Ok<EnvironmentObligationDetails>> ApproveAsync(
        Guid id, Guid thresholdId, HttpContext http, EnvironmentService obligations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await obligations.ApproveAsync(
            http.GetSession(), id, thresholdId,
            WriteKeys.Read(http.Request, $"ApproveEnvironmentThreshold:{id}", thresholdId), ObligationAt(http, id),
            cancellationToken));

    private static async Task<Ok<EnvironmentObligationDetails>> RefuseAsync(
        Guid id, Guid thresholdId, EnvironmentThresholdRefusal refusal, HttpContext http,
        EnvironmentService obligations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await obligations.RefuseAsync(
            http.GetSession(), id, thresholdId, refusal,
            WriteKeys.Read(http.Request, $"RefuseEnvironmentThreshold:{thresholdId}", refusal), ObligationAt(http, id),
            cancellationToken));

    private static async Task<Ok<EnvironmentObligationDetails>> AddDocumentAsync(
        Guid id, NewEnvironmentDocument request, HttpContext http, EnvironmentService obligations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await obligations.AddDocumentAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"AddEnvironmentDocument:{id}", request),
            ObligationAt(http, id), cancellationToken));

    /// <summary>Never kept by the browser, so every download asks for the rights again.</summary>
    private static async Task<FileContentHttpResult> ExportAsync(
        Guid facilityId, DateOnly from, DateOnly to, HttpContext http, EnvironmentEvidence evidence,
        CancellationToken cancellationToken, string? language = null)
    {
        var file = await evidence.ExportAsync(http.GetSession(), facilityId, from, to, language, cancellationToken);
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(file.Content, file.ContentType, file.Name);
    }
}
