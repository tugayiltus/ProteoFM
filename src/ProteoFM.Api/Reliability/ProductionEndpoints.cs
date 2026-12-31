using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.Api.Reliability;

internal static class ProductionEndpoints
{
    public static void MapProduction(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/assets/{assetId:guid}/production-records", ListAsync).WithName("ListProductionRecords");
        organization.MapPost("/assets/{assetId:guid}/production-records", CreateAsync)
            .WithName("CreateProductionRecord");
        organization.MapPost("/production-records/{id:guid}/withdraw", WithdrawAsync)
            .WithName("WithdrawProductionRecord");
        organization.MapGet("/assets/{assetId:guid}/effectiveness", ReadEffectivenessAsync)
            .WithName("GetAssetEffectiveness");
    }

    private static async Task<Ok<Page<ProductionRecordItem>>> ListAsync(
        Guid assetId, HttpContext http, ProductionService production, CancellationToken cancellationToken,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await production.ListAsync(
            http.GetSession(), assetId, new(page, pageSize), cancellationToken));

    private static async Task<Created<ProductionRecordItem>> CreateAsync(
        Guid assetId, NewProductionRecord request, HttpContext http, ProductionService production,
        CancellationToken cancellationToken)
    {
        var created = await production.CreateAsync(
            http.GetSession(), assetId, request,
            WriteKeys.Read(http.Request, $"CreateProductionRecord:{assetId}", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ProductionRecordItem>> WithdrawAsync(
        Guid id, ProductionWithdrawal withdrawal, HttpContext http, ProductionService production,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await production.WithdrawAsync(
            http.GetSession(), id, withdrawal,
            WriteKeys.Read(http.Request, $"WithdrawProductionRecord:{id}", withdrawal), Collection(http),
            cancellationToken));

    private static async Task<Ok<AssetEffectiveness>> ReadEffectivenessAsync(
        Guid assetId, HttpContext http, ProductionService production, CancellationToken cancellationToken,
        DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await production.ReadEffectivenessAsync(
            http.GetSession(), assetId, from, to, cancellationToken));

    private static string Collection(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/production-records";
}
