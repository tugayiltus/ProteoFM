using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Organizations;

internal static class DepartmentEndpoints
{
    public static void MapDepartments(this IEndpointRouteBuilder organization)
    {
        var departments = organization.MapGroup("/departments");
        departments.MapGet("", ListAsync).WithName("ListDepartments");
        departments.MapPost("", CreateAsync).WithName("CreateDepartment");
        departments.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateDepartment");
        departments.MapPut("/{id:guid}/members", SetMembersAsync).WithName("SetDepartmentMembers");
        departments.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateDepartment");
        departments.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateDepartment");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/departments";

    private static async Task<Ok<Page<DepartmentItem>>> ListAsync(
        HttpContext http, DepartmentService departments, CancellationToken cancellationToken, string? search = null,
        bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await departments.ListAsync(
            http.GetSession(), search, active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<DepartmentItem>> CreateAsync(
        NewDepartment request, HttpContext http, DepartmentService departments, CancellationToken cancellationToken)
    {
        var created = await departments.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateDepartment", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<DepartmentItem>> UpdateAsync(
        Guid id, DepartmentChange change, HttpContext http, DepartmentService departments, CancellationToken cancellationToken) =>
        TypedResults.Ok(await departments.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateDepartment:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<DepartmentItem>> SetMembersAsync(
        Guid id, MemberSelection selection, HttpContext http, DepartmentService departments,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await departments.SetMembersAsync(
            http.GetSession(), id, selection, WriteKeys.Read(http.Request, $"SetDepartmentMembers:{id}", selection),
            Collection(http), cancellationToken));

    private static async Task<Ok<DepartmentItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, DepartmentService departments, CancellationToken cancellationToken) =>
        TypedResults.Ok(await departments.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateDepartment:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<DepartmentItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, DepartmentService departments, CancellationToken cancellationToken) =>
        TypedResults.Ok(await departments.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateDepartment:{id}", body), Collection(http), cancellationToken));
}
