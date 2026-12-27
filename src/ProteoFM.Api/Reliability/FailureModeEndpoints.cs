using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.Api.Reliability;

internal static class FailureModeEndpoints
{
    public static void MapFailureModes(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/failure-modes");
        group.MapGet("", ListAsync).WithName("ListFailureModes");
        group.MapPost("", CreateAsync).WithName("CreateFailureMode");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateFailureMode");
        group.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateFailureMode");
        group.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateFailureMode");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/failure-modes";

    private static async Task<Ok<Page<FailureModeItem>>> ListAsync(
        HttpContext http, FailureModeService modes, CancellationToken cancellationToken, string? search = null,
        bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await modes.ListAsync(
            http.GetSession(), search, active, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<FailureModeItem>> CreateAsync(
        NewFailureMode request, HttpContext http, FailureModeService modes, CancellationToken cancellationToken)
    {
        var created = await modes.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateFailureMode", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<FailureModeItem>> UpdateAsync(
        Guid id, FailureModeChange change, HttpContext http, FailureModeService modes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await modes.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateFailureMode:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<FailureModeItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, FailureModeService modes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await modes.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateFailureMode:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<FailureModeItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, FailureModeService modes,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await modes.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateFailureMode:{id}", body), Collection(http), cancellationToken));
}
