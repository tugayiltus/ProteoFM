using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Findings;

internal static class FindingEndpoints
{
    public static void MapFindings(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/findings");
        group.MapGet("", ListAsync).WithName("ListFindings");
        group.MapPost("", CreateAsync).WithName("CreateFinding");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetFinding");
        group.MapGet("/{id:guid}/history", ReadHistoryAsync).WithName("GetFindingHistory");
        group.MapPost("/{id:guid}/assign", AssignAsync).WithName("AssignFinding");
        group.MapPost("/{id:guid}/correct", CorrectAsync).WithName("CorrectFinding");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/findings";

    private static async Task<Ok<Page<FindingItem>>> ListAsync(
        HttpContext http, FindingReader findings, CancellationToken cancellationToken, bool mine = false,
        Guid? facilityId = null, Guid? inspectionId = null, Guid? workOrderId = null, FindingSeverity? severity = null,
        int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("severity", severity));
        return TypedResults.Ok(await findings.ListAsync(
            http.GetSession(), new FindingFilter(mine, facilityId, inspectionId, workOrderId, severity),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<FindingDetails>> CreateAsync(
        NewFinding request, HttpContext http, FindingService findings, CancellationToken cancellationToken)
    {
        var created = await findings.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateFinding", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<FindingDetails>> GetAsync(
        Guid id, HttpContext http, FindingReader findings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await findings.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<FindingHistoryItem>>> ReadHistoryAsync(
        Guid id, HttpContext http, FindingReader findings, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await findings.ReadHistoryAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<FindingDetails>> AssignAsync(
        Guid id, FindingAssignment body, HttpContext http, FindingService findings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await findings.AssignAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AssignFinding:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<FindingDetails>> CorrectAsync(
        Guid id, NewCorrection body, HttpContext http, FindingService findings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await findings.CorrectAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"CorrectFinding:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));
}
