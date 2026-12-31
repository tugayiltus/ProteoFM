using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.Api.Reliability;

internal static class RiskEndpoints
{
    public static void MapRisks(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/risks", ListAsync).WithName("ListRisks");
        organization.MapGet("/risks/{id:guid}", ReadAsync).WithName("GetRisk");
        organization.MapGet("/assets/{assetId:guid}/health", ReadHealthAsync).WithName("GetAssetHealth");
        organization.MapGet("/assets/{assetId:guid}/risk-review", ReviewAsync).WithName("ReviewAssetRisks");
    }

    private static async Task<Ok<Page<RiskItem>>> ListAsync(
        HttpContext http, RiskReader risks, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? assetId = null, RiskKind? kind = null, RiskConfidence? confidence = null, bool? isOpen = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await risks.ListAsync(
            http.GetSession(), new(facilityId, assetId, kind, confidence, isOpen), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<RiskItem>> ReadAsync(
        Guid id, HttpContext http, RiskReader risks, CancellationToken cancellationToken) =>
        TypedResults.Ok(await risks.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<AssetHealth>> ReadHealthAsync(
        Guid assetId, HttpContext http, RiskReader risks, CancellationToken cancellationToken) =>
        TypedResults.Ok(await risks.ReadHealthAsync(http.GetSession(), assetId, cancellationToken));

    private static async Task<Ok<RiskReview>> ReviewAsync(
        Guid assetId, HttpContext http, RiskReviewService review, CancellationToken cancellationToken,
        DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await review.ReadAsync(http.GetSession(), assetId, from, to, cancellationToken));
}
