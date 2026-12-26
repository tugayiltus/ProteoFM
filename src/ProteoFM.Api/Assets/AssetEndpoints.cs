using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Assets;

internal static class AssetEndpoints
{
    public static void MapAssets(this IEndpointRouteBuilder organization)
    {
        var assets = organization.MapGroup("/assets");
        assets.MapGet("", ListAsync).WithName("ListAssets");
        assets.MapPost("", CreateAsync).WithName("CreateAsset");
        assets.MapGet("/lookup", LookupAsync).WithName("LookupAssets");
        assets.MapGet("/critical", ListCriticalAsync).WithName("ListCriticalAssets");
        assets.MapGet("/{id:guid}", ReadAsync).WithName("GetAsset");
        assets.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateAsset");
        assets.MapGet("/{id:guid}/children", ReadChildrenAsync).WithName("ListAssetChildren");
        assets.MapGet("/{id:guid}/history", ReadHistoryAsync).WithName("GetAssetHistory");
        assets.MapPost("/{id:guid}/operating-status", SetOperatingStatusAsync).WithName("SetAssetOperatingStatus");
        assets.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateAsset");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/assets";

    private static async Task<Ok<Page<AssetItem>>> ListAsync(
        HttpContext http, AssetReader assets, CancellationToken cancellationToken, string? search = null,
        Guid? categoryId = null, Guid? facilityId = null, OperatingStatus? operatingStatus = null,
        Criticality? criticality = null, bool? active = null, Guid? locationId = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await assets.ListAsync(
            http.GetSession(),
            new AssetFilter(search, categoryId, facilityId, operatingStatus, criticality, active, locationId),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<AssetItem>>> ListCriticalAsync(
        HttpContext http, AssetReader assets, CancellationToken cancellationToken, string? search = null,
        Guid? categoryId = null, Guid? facilityId = null, OperatingStatus? operatingStatus = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await assets.ListAsync(
            http.GetSession(),
            new AssetFilter(search, categoryId, facilityId, operatingStatus, Criticality.Critical, Active: true),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<AssetName>>> LookupAsync(
        HttpContext http, AssetReader assets, CancellationToken cancellationToken, string? search = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await assets.LookupAsync(
            http.GetSession(), search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<AssetDetails>> ReadAsync(
        Guid id, HttpContext http, AssetReader assets, CancellationToken cancellationToken) =>
        TypedResults.Ok(await assets.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<IReadOnlyList<AssetItem>>> ReadChildrenAsync(
        Guid id, HttpContext http, AssetReader assets, CancellationToken cancellationToken) =>
        TypedResults.Ok(await assets.ReadChildrenAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<AssetHistoryItem>>> ReadHistoryAsync(
        Guid id, HttpContext http, AssetReader assets, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await assets.ReadHistoryAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<AssetDetails>> CreateAsync(
        NewAsset request, HttpContext http, AssetService assets, CancellationToken cancellationToken)
    {
        var created = await assets.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateAsset", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<AssetDetails>> UpdateAsync(
        Guid id, AssetChange change, HttpContext http, AssetService assets, CancellationToken cancellationToken) =>
        TypedResults.Ok(await assets.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateAsset:{id}", change), Collection(http),
            cancellationToken));

    private static async Task<Ok<AssetDetails>> SetOperatingStatusAsync(
        Guid id, OperatingStatusChange change, HttpContext http, AssetService assets,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await assets.SetOperatingStatusAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"SetAssetOperatingStatus:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<AssetDetails>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, AssetService assets, CancellationToken cancellationToken) =>
        TypedResults.Ok(await assets.DeactivateAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"DeactivateAsset:{id}", body),
            Collection(http), cancellationToken));
}
