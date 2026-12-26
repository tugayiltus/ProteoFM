using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>The catalog for the portal. The photos for its forms are in the file endpoints.</summary>
internal static class RequestCatalogEndpoints
{
    public static void MapRequestCatalog(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/request-catalog");
        group.MapGet("", ReadAsync).WithName("GetRequestCatalog");
        group.MapGet("/{id:guid}/versions/{number:int}", ReadFormAsync).WithName("GetRequestCatalogForm");
    }

    private static async Task<Ok<RequestCatalog>> ReadAsync(
        HttpContext http, RequestCatalogService catalog, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? categoryId = null, string? search = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await catalog.ReadAsync(
            http.GetSession(), facilityId, categoryId, search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<PublishedDefinition>> ReadFormAsync(
        Guid id, int number, HttpContext http, RequestCatalogService catalog, CancellationToken cancellationToken,
        Guid? facilityId = null) =>
        TypedResults.Ok(await catalog.ReadFormAsync(http.GetSession(), id, number, facilityId, cancellationToken));
}
