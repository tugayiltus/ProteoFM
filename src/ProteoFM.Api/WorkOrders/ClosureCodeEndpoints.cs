using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

internal static class ClosureCodeEndpoints
{
    public static void MapClosureCodes(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/closure-codes");
        group.MapGet("", ListAsync).WithName("ListClosureCodes");
        group.MapPost("", CreateAsync).WithName("CreateClosureCode");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateClosureCode");
        group.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateClosureCode");
        group.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateClosureCode");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/closure-codes";

    private static async Task<Ok<Page<ClosureCodeItem>>> ListAsync(
        HttpContext http, ClosureCodeService codes, CancellationToken cancellationToken, string? search = null,
        bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await codes.ListAsync(
            http.GetSession(), search, active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<ClosureCodeItem>> CreateAsync(
        NewClosureCode request, HttpContext http, ClosureCodeService codes, CancellationToken cancellationToken)
    {
        var created = await codes.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateClosureCode", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ClosureCodeItem>> UpdateAsync(
        Guid id, ClosureCodeChange change, HttpContext http, ClosureCodeService codes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await codes.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateClosureCode:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<ClosureCodeItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, ClosureCodeService codes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await codes.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateClosureCode:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<ClosureCodeItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, ClosureCodeService codes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await codes.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateClosureCode:{id}", body), Collection(http), cancellationToken));
}
