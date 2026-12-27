using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Reliability;

internal static class ReliabilityEndpoints
{
    public static void MapReliability(this IEndpointRouteBuilder organization)
    {
        organization.MapFailureModes();
        var downtimes = organization.MapGroup("/assets/{assetId:guid}/downtimes");
        downtimes.MapGet("", ListAsync).WithName("ListDowntimes");
        downtimes.MapPost("", RecordAsync).WithName("RecordDowntime");
        downtimes.MapGet("/{id:guid}", ReadAsync).WithName("GetDowntime");
        downtimes.MapPut("/{id:guid}", CorrectAsync).WithName("CorrectDowntime");
        downtimes.MapPost("/{id:guid}/end", EndAsync).WithName("EndDowntime");
        organization.MapGet("/assets/{assetId:guid}/reliability", ReadFiguresAsync).WithName("GetAssetReliability");
        organization.MapGet("/reports/critical-assets", ListCriticalAsync).WithName("ListCriticalAssetReliability");
    }

    private static string Collection(HttpContext http, Guid assetId) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/assets/{assetId}/downtimes";

    private static async Task<Ok<Page<DowntimeItem>>> ListAsync(
        Guid assetId, HttpContext http, DowntimeReader downtimes, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await downtimes.ListAsync(
            http.GetSession(), assetId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<DowntimeDetails>> ReadAsync(
        Guid assetId, Guid id, HttpContext http, DowntimeReader downtimes, CancellationToken cancellationToken) =>
        TypedResults.Ok(await downtimes.ReadAsync(http.GetSession(), assetId, id, cancellationToken));

    private static async Task<Created<DowntimeItem>> RecordAsync(
        Guid assetId, DowntimeInput request, HttpContext http, DowntimeService downtimes,
        CancellationToken cancellationToken)
    {
        var collection = Collection(http, assetId);
        var recorded = await downtimes.RecordAsync(
            http.GetSession(), assetId, request, WriteKeys.Read(http.Request, $"RecordDowntime:{assetId}", request),
            collection, cancellationToken);
        return TypedResults.Created($"{collection}/{recorded.Id}", recorded);
    }

    private static async Task<Ok<DowntimeItem>> EndAsync(
        Guid assetId, Guid id, DowntimeEnd request, HttpContext http, DowntimeService downtimes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await downtimes.EndAsync(
            http.GetSession(), assetId, id, request, WriteKeys.Read(http.Request, $"EndDowntime:{id}", request),
            Collection(http, assetId), cancellationToken));

    private static async Task<Ok<DowntimeItem>> CorrectAsync(
        Guid assetId, Guid id, DowntimeCorrectionInput request, HttpContext http, DowntimeService downtimes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await downtimes.CorrectAsync(
            http.GetSession(), assetId, id, request, WriteKeys.Read(http.Request, $"CorrectDowntime:{id}", request),
            Collection(http, assetId), cancellationToken));

    private static async Task<Ok<AssetReliabilityDetails>> ReadFiguresAsync(
        Guid assetId, HttpContext http, ReliabilityService reliability, CancellationToken cancellationToken,
        bool? today = null, DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await reliability.ReadAsync(
            http.GetSession(), assetId, WorkPeriod.Read(today, from, to), cancellationToken));

    private static async Task<Ok<Page<CriticalAssetReliability>>> ListCriticalAsync(
        HttpContext http, ReliabilityService reliability, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? today = null, DateOnly? from = null, DateOnly? to = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reliability.ListCriticalAsync(
            http.GetSession(), facilityId, WorkPeriod.Read(today, from, to), new PageRequest(page, pageSize),
            cancellationToken));
}
