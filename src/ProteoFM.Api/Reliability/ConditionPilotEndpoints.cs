using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.Api.Reliability;

internal static class ConditionPilotEndpoints
{
    public static void MapConditionPilots(this IEndpointRouteBuilder organization)
    {
        var pilots = organization.MapGroup("/assets/{assetId:guid}/condition-pilots");
        pilots.MapGet("", ListAsync).WithName("ListConditionPilots");
        pilots.MapPost("", CreateAsync).WithName("CreateConditionPilot");
        pilots.MapGet("/{id:guid}", ReadAsync).WithName("GetConditionPilot");
    }

    private static async Task<Ok<Page<ConditionPilotItem>>> ListAsync(
        Guid assetId, HttpContext http, ConditionPilotService pilots, CancellationToken cancellationToken,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await pilots.ListAsync(http.GetSession(), assetId, new(page, pageSize), cancellationToken));

    private static async Task<Created<ConditionPilotItem>> CreateAsync(
        Guid assetId, NewConditionPilot request, HttpContext http, ConditionPilotService pilots,
        CancellationToken cancellationToken)
    {
        var collection = $"/api/v1/orgs/{http.GetSession().TenantId}/assets/{assetId}/condition-pilots";
        var created = await pilots.CreateAsync(
            http.GetSession(), assetId, request, WriteKeys.Read(http.Request, $"CreateConditionPilot:{assetId}", request),
            collection, cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<ConditionPilotItem>> ReadAsync(
        Guid assetId, Guid id, HttpContext http, ConditionPilotService pilots, CancellationToken cancellationToken) =>
        TypedResults.Ok(await pilots.ReadAsync(http.GetSession(), assetId, id, cancellationToken));
}
