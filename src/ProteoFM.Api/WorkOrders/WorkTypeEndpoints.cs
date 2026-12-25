using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

internal static class WorkTypeEndpoints
{
    public static void MapWorkTypes(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/work-types");
        group.MapGet("", ListAsync).WithName("ListWorkTypes");
        group.MapPost("", CreateAsync).WithName("CreateWorkType");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateWorkType");
        group.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateWorkType");
        group.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateWorkType");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/work-types";

    private static async Task<Ok<Page<WorkTypeItem>>> ListAsync(
        HttpContext http, WorkTypeService types, CancellationToken cancellationToken, string? search = null,
        string[]? key = null, bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await types.ListAsync(
            http.GetSession(), search, key ?? [], active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<WorkTypeItem>> CreateAsync(
        NewWorkType request, HttpContext http, WorkTypeService types, CancellationToken cancellationToken)
    {
        var created = await types.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateWorkType", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<WorkTypeItem>> UpdateAsync(
        Guid id, WorkTypeChange change, HttpContext http, WorkTypeService types,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateWorkType:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<WorkTypeItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, WorkTypeService types,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateWorkType:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<WorkTypeItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, WorkTypeService types,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateWorkType:{id}", body), Collection(http), cancellationToken));
}
