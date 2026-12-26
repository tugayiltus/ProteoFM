using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>The portal: what a person asked for, and what is needed to ask. The photos are in the file endpoints.</summary>
internal static class RequestEndpoints
{
    public static void MapRequests(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/requests");
        group.MapPost("", CreateAsync).WithName("CreateRequest");
        group.MapGet("/locations", ListLocationsAsync).WithName("ListRequestLocations");
        group.MapGet("/locations/{id:guid}", ReadLocationAsync).WithName("GetRequestLocation");
        group.MapGet("/assets/{id:guid}", ReadAssetAsync).WithName("GetRequestAsset");
        group.MapGet("/mine", ListMineAsync).WithName("ListMyRequests");
        group.MapGet("/mine/{id:guid}", ReadMineAsync).WithName("GetMyRequest");
        group.MapPost("/mine/{id:guid}/cancel", CancelMineAsync).WithName("CancelMyRequest");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/requests/mine";

    private static async Task<Created<PortalRequest>> CreateAsync(
        NewRequest request, HttpContext http, RequestService requests, CancellationToken cancellationToken)
    {
        var named = request with { Proof = request.Proof?.WithoutPosition() };
        var created = await requests.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateRequest", named), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<Page<RequestLocation>>> ListLocationsAsync(
        HttpContext http, RequestService requests, CancellationToken cancellationToken, string? search = null,
        Guid? facilityId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await requests.ListLocationsAsync(
            http.GetSession(), search, facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<RequestLocation>> ReadLocationAsync(
        Guid id, HttpContext http, RequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.ReadLocationAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<RequestAsset>> ReadAssetAsync(
        Guid id, HttpContext http, RequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.ReadAssetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<PortalRequestItem>>> ListMineAsync(
        HttpContext http, RequestService requests, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await requests.ListMineAsync(
            http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<PortalRequest>> ReadMineAsync(
        Guid id, HttpContext http, RequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.ReadMineAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<PortalRequest>> CancelMineAsync(
        Guid id, VersionBody body, HttpContext http, RequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.CancelMineAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"CancelMyRequest:{id}", body),
            Collection(http), cancellationToken));
}
