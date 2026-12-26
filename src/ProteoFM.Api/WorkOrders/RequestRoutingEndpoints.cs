using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>The rules that send requests to a target: the draft and what is published.</summary>
internal static class RequestRoutingEndpoints
{
    public static void MapRequestRouting(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/request-routing");
        group.MapGet("", GetDraftAsync).WithName("GetRequestRouting");
        group.MapPut("", SaveDraftAsync).WithName("SaveRequestRouting");
        group.MapPost("/publish", PublishAsync).WithName("PublishRequestRouting");
        group.MapPost("/preview", PreviewAsync).WithName("PreviewRequestRouting");
        group.MapGet("/versions", ListVersionsAsync).WithName("ListRequestRoutingVersions");
        group.MapGet("/versions/{number:int}", GetVersionAsync).WithName("GetRequestRoutingVersion");
    }

    private static string Address(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/request-routing";

    private static async Task<Ok<RequestRoutingDraft>> GetDraftAsync(
        HttpContext http, RequestRoutingService routing, CancellationToken cancellationToken) =>
        TypedResults.Ok(await routing.GetDraftAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<RequestRoutingDraft>> SaveDraftAsync(
        RequestRoutingChange change, HttpContext http, RequestRoutingService routing, CancellationToken cancellationToken) =>
        TypedResults.Ok(await routing.SaveDraftAsync(
            http.GetSession(), change, WriteKeys.Read(http.Request, "SaveRequestRouting", change), Address(http),
            cancellationToken));

    private static async Task<Ok<RequestRoutingDraft>> PublishAsync(
        VersionBody body, HttpContext http, RequestRoutingService routing, CancellationToken cancellationToken) =>
        TypedResults.Ok(await routing.PublishAsync(
            http.GetSession(), body.Version, WriteKeys.Read(http.Request, "PublishRequestRouting", body), Address(http),
            cancellationToken));

    private static async Task<Ok<RoutingPreview>> PreviewAsync(
        RoutingSample sample, HttpContext http, RequestRoutingService routing, CancellationToken cancellationToken) =>
        TypedResults.Ok(await routing.PreviewAsync(http.GetSession(), sample, cancellationToken));

    private static async Task<Ok<Page<PublishedRoutingItem>>> ListVersionsAsync(
        HttpContext http, RequestRoutingService routing, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await routing.ListVersionsAsync(
            http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<PublishedRouting>> GetVersionAsync(
        int number, HttpContext http, RequestRoutingService routing, CancellationToken cancellationToken) =>
        TypedResults.Ok(await routing.GetVersionAsync(http.GetSession(), number, cancellationToken));
}
