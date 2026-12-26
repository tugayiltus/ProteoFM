using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Locations;

/// <summary>The version that the person saw.</summary>
internal sealed record VersionBody(int Version);

internal static class LocationEndpoints
{
    public static void MapLocations(this IEndpointRouteBuilder organization)
    {
        var locations = organization.MapGroup("/locations");
        locations.MapGet("", ListAsync).WithName("ListLocations");
        locations.MapPost("", CreateAsync).WithName("CreateLocation");
        locations.MapGet("/tree", GetTreeAsync).WithName("GetLocationTree");
        locations.MapGet("/{id:guid}", GetAsync).WithName("GetLocation");
        locations.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateLocation");
        locations.MapPost("/{id:guid}/copy", CopyAsync).WithName("CopyLocation");
        locations.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateLocation");
        locations.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateLocation");
        locations.MapGet("/{id:guid}/deactivation-impact", GetImpactAsync).WithName("GetLocationDeactivationImpact");
        locations.MapGet("/{id:guid}/history", GetHistoryAsync).WithName("GetLocationHistory");
        locations.MapGet("/{id:guid}/work", ListWorkAsync).WithName("ListLocationWork");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/locations";

    private static async Task<Ok<Page<LocationItem>>> ListAsync(
        HttpContext http, LocationReader locations, CancellationToken cancellationToken, string? search = null,
        Guid? facilityId = null, LocationKind? kind = null, bool? active = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await locations.ListAsync(
            http.GetSession(), new LocationFilter(search, facilityId, kind, active), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<IReadOnlyList<LocationItem>>> GetTreeAsync(
        HttpContext http, LocationReader locations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await locations.ReadTreeAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<LocationDetails>> GetAsync(
        Guid id, HttpContext http, LocationReader locations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await locations.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<DeactivationImpact>> GetImpactAsync(
        Guid id, HttpContext http, LocationReader locations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await locations.ReadImpactAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<LocationHistoryItem>>> GetHistoryAsync(
        Guid id, HttpContext http, LocationReader locations, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await locations.ReadHistoryAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<WorkOrderItem>>> ListWorkAsync(
        Guid id, HttpContext http, WorkOrderReader workOrders, CancellationToken cancellationToken, bool open = true,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await workOrders.ListAtAsync(
            http.GetSession(), id, open, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<LocationDetails>> CreateAsync(
        NewLocation request, HttpContext http, LocationService locations, CancellationToken cancellationToken)
    {
        var collection = Collection(http);
        var created = await locations.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateLocation", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Created<LocationDetails>> CopyAsync(
        Guid id, LocationCopy request, HttpContext http, LocationService locations, CancellationToken cancellationToken)
    {
        var collection = Collection(http);
        var copy = await locations.CopyAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"CopyLocation:{id}", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{copy.Id}", copy);
    }

    private static async Task<Ok<LocationDetails>> UpdateAsync(
        Guid id, LocationChange change, HttpContext http, LocationService locations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await locations.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateLocation:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<LocationDetails>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, LocationService locations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await locations.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateLocation:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<LocationDetails>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, LocationService locations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await locations.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateLocation:{id}", body), Collection(http), cancellationToken));
}
