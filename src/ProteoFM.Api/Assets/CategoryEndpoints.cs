using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Assets;

internal static class CategoryEndpoints
{
    public static void MapAssetCategories(this IEndpointRouteBuilder organization)
    {
        var categories = organization.MapGroup("/asset-categories");
        categories.MapGet("", ListAsync).WithName("ListAssetCategories");
        categories.MapPost("", CreateAsync).WithName("CreateAssetCategory");
        categories.MapGet("/{id:guid}", ReadAsync).WithName("GetAssetCategory");
        categories.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateAssetCategory");
        categories.MapPut("/{id:guid}/attributes", ReplaceAttributesAsync).WithName("ReplaceAssetCategoryAttributes");
        categories.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateAssetCategory");
        categories.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateAssetCategory");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/asset-categories";

    private static async Task<Ok<Page<CategoryItem>>> ListAsync(
        HttpContext http, CategoryService categories, CancellationToken cancellationToken, string? search = null,
        bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await categories.ListAsync(
            http.GetSession(), search, active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<CategoryItem>> ReadAsync(
        Guid id, HttpContext http, CategoryService categories, CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<CategoryItem>> CreateAsync(
        NewCategory request, HttpContext http, CategoryService categories, CancellationToken cancellationToken)
    {
        var created = await categories.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateAssetCategory", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<CategoryItem>> UpdateAsync(
        Guid id, CategoryChange change, HttpContext http, CategoryService categories,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateAssetCategory:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<CategoryItem>> ReplaceAttributesAsync(
        Guid id, AttributeSelection selection, HttpContext http, CategoryService categories,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.ReplaceAttributesAsync(
            http.GetSession(), id, selection,
            WriteKeys.Read(http.Request, $"ReplaceAssetCategoryAttributes:{id}", selection), Collection(http),
            cancellationToken));

    private static async Task<Ok<CategoryItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, CategoryService categories, CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateAssetCategory:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<CategoryItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, CategoryService categories, CancellationToken cancellationToken) =>
        TypedResults.Ok(await categories.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateAssetCategory:{id}", body), Collection(http), cancellationToken));
}
