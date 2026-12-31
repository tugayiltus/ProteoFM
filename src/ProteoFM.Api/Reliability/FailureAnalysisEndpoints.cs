using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.Api.Reliability;

internal static class FailureAnalysisEndpoints
{
    public static void MapFailureAnalyses(this IEndpointRouteBuilder organization)
    {
        var analyses = organization.MapGroup("/failure-analyses");
        analyses.MapGet("", ListAsync).WithName("ListFailureAnalyses");
        analyses.MapPost("", CreateAsync).WithName("CreateFailureAnalysis");
        analyses.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateFailureAnalysis");
        analyses.MapGet("/{id:guid}/history", ReadHistoryAsync).WithName("GetFailureAnalysisHistory");
    }

    private static async Task<Ok<Page<FailureAnalysisItem>>> ListAsync(
        HttpContext http, FailureAnalysisService analyses, CancellationToken cancellationToken,
        Guid? facilityId = null, Guid? assetId = null, Guid? categoryId = null, bool? isActive = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await analyses.ListAsync(
            http.GetSession(), new(facilityId, assetId, categoryId, isActive), new(page, pageSize),
            cancellationToken));

    private static async Task<Created<FailureAnalysisItem>> CreateAsync(
        NewFailureAnalysis request, HttpContext http, FailureAnalysisService analyses,
        CancellationToken cancellationToken)
    {
        var created = await analyses.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateFailureAnalysis", request),
            Collection(http), cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<FailureAnalysisItem>> UpdateAsync(
        Guid id, FailureAnalysisUpdate change, HttpContext http, FailureAnalysisService analyses,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await analyses.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateFailureAnalysis:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<Page<FailureAnalysisChangeItem>>> ReadHistoryAsync(
        Guid id, HttpContext http, FailureAnalysisService analyses, CancellationToken cancellationToken,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await analyses.ReadHistoryAsync(
            http.GetSession(), id, new(page, pageSize), cancellationToken));

    private static string Collection(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/failure-analyses";
}
