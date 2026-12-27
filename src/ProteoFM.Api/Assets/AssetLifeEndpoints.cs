using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Assets;

/// <summary>The history of an asset, its way back into use and its value for planning.</summary>
internal static class AssetLifeEndpoints
{
    public static void MapAssetLife(this IEndpointRouteBuilder organization)
    {
        var assets = organization.MapGroup("/assets/{id:guid}");
        assets.MapGet("/events", ListAsync).WithName("ListAssetEvents");
        assets.MapPost("/events", AddAsync).WithName("AddAssetEvent");
        assets.MapPost("/reactivate", ReturnAsync).WithName("ReactivateAsset");
        assets.MapGet("/depreciation", CalculateAsync).WithName("GetAssetDepreciation")
            .WithDescription("A scenario for planning. It stores nothing and makes no accounting entry.");
    }

    private static string Location(HttpContext http, Guid id) => $"/api/v1/orgs/{http.GetSession().TenantId}/assets/{id}";

    private static async Task<Ok<Page<AssetEventItem>>> ListAsync(
        Guid id, HttpContext http, AssetLifeService life, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await life.ListAsync(http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<AssetEventItem>> AddAsync(
        Guid id, NewAssetEvent body, HttpContext http, AssetLifeService life, CancellationToken cancellationToken)
    {
        var location = $"{Location(http, id)}/events";
        return TypedResults.Created(location, await life.AddAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AddAssetEvent:{id}", body), location,
            cancellationToken));
    }

    private static async Task<Ok<AssetDetails>> ReturnAsync(
        Guid id, AssetReturn body, HttpContext http, AssetLifeService life, CancellationToken cancellationToken) =>
        TypedResults.Ok(await life.ReturnAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ReactivateAsset:{id}", body), Location(http, id),
            cancellationToken));

    private static async Task<Ok<DepreciationScenario>> CalculateAsync(
        Guid id, DepreciationMethod method, decimal cost, string currency, int months, DateOnly startsOn, HttpContext http,
        DepreciationService depreciation, CancellationToken cancellationToken, decimal residual = 0,
        DepreciationPeriod period = DepreciationPeriod.Year, decimal factor = Depreciation.UsualFactor,
        DateOnly? renewsOn = null, decimal? renewalPrice = null)
    {
        QueryValues.Check(("method", method), ("period", period));
        return TypedResults.Ok(await depreciation.CalculateAsync(
            http.GetSession(), id,
            new DepreciationQuestion(
                new DepreciationPlan(method, cost, residual, months, startsOn, period, factor), currency, renewsOn,
                renewalPrice),
            cancellationToken));
    }
}
