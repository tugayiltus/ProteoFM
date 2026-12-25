using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

internal static class TemplateEndpoints
{
    public static void MapWorkOrderTemplates(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/work-order-templates");
        group.MapGet("", ListAsync).WithName("ListWorkOrderTemplates");
        group.MapPost("", CreateAsync).WithName("CreateWorkOrderTemplate");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetWorkOrderTemplate");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateWorkOrderTemplate");
        group.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateWorkOrderTemplate");
        group.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateWorkOrderTemplate");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/work-order-templates";

    private static async Task<Ok<Page<WorkOrderTemplateItem>>> ListAsync(
        HttpContext http, TemplateService templates, CancellationToken cancellationToken, string? search = null,
        bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await templates.ListAsync(
            http.GetSession(), search, active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<WorkOrderTemplateItem>> GetAsync(
        Guid id, HttpContext http, TemplateService templates, CancellationToken cancellationToken) =>
        TypedResults.Ok(await templates.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<WorkOrderTemplateItem>> CreateAsync(
        NewWorkOrderTemplate request, HttpContext http, TemplateService templates, CancellationToken cancellationToken)
    {
        var created = await templates.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateWorkOrderTemplate", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<WorkOrderTemplateItem>> UpdateAsync(
        Guid id, WorkOrderTemplateChange change, HttpContext http, TemplateService templates,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await templates.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateWorkOrderTemplate:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<WorkOrderTemplateItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, TemplateService templates,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await templates.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateWorkOrderTemplate:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<WorkOrderTemplateItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, TemplateService templates,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await templates.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateWorkOrderTemplate:{id}", body), Collection(http), cancellationToken));
}
