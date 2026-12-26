using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

internal static class RequestCategoryEndpoints
{
    public static void MapRequestCategories(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/request-categories");
        group.MapGet("", ListAsync).WithName("ListRequestCategories");
        group.MapPost("", CreateAsync).WithName("CreateRequestCategory");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateRequestCategory");
        group.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateRequestCategory");
        group.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateRequestCategory");
        group.MapGet("/{id:guid}/placement", GetPlacementAsync).WithName("GetRequestCategoryPlacement");
        group.MapPut("/{id:guid}/placement", UpdatePlacementAsync).WithName("UpdateRequestCategoryPlacement");
    }

    private static async Task<Ok<CategoryPlacement>> GetPlacementAsync(
        Guid id, HttpContext http, CategoryTreeService tree, CancellationToken cancellationToken) =>
        TypedResults.Ok(await tree.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<CategoryPlacement>> UpdatePlacementAsync(
        Guid id, CategoryPlacementChange change, HttpContext http, CategoryTreeService tree,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await tree.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateRequestCategoryPlacement:{id}", change),
            $"{Collection(http)}/{id}/placement", cancellationToken));

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/request-categories";

    private static async Task<Ok<Page<RequestCategoryItem>>> ListAsync(
        HttpContext http, RequestCategoryService categories, CancellationToken cancellationToken, string? search = null,
        bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await categories.ListAsync(
            http.GetSession(), search, active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<RequestCategoryItem>> CreateAsync(
        NewRequestCategory request, HttpContext http, RequestCategoryService categories, CancellationToken cancellationToken)
    {
        var created = await categories.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateRequestCategory", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<RequestCategoryItem>> UpdateAsync(
        Guid id, RequestCategoryChange change, HttpContext http, RequestCategoryService categories,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateRequestCategory:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<RequestCategoryItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, RequestCategoryService categories,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateRequestCategory:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<RequestCategoryItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, RequestCategoryService categories,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateRequestCategory:{id}", body), Collection(http), cancellationToken));
}
