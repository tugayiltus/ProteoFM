using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Members;

internal static class JoinEndpoints
{
    public static void MapJoinAdministration(this IEndpointRouteBuilder organization)
    {
        var links = organization.MapGroup("/join-links");
        links.MapGet("", ListLinksAsync).WithName("ListJoinLinks");
        links.MapGet("/mail-limit", ReadMailLimitAsync).WithName("GetJoinMailLimit");
        links.MapPost("", CreateLinkAsync).WithName("CreateJoinLink");
        links.MapPost("/{id:guid}/revoke", RevokeLinkAsync).WithName("RevokeJoinLink").AllowAfterTrial();
        var requests = organization.MapGroup("/join-requests");
        requests.MapGet("", ListRequestsAsync).WithName("ListJoinRequests");
        requests.MapPost("/{id:guid}/approve", ApproveAsync).WithName("ApproveJoinRequest");
        requests.MapPost("/{id:guid}/reject", RejectAsync).WithName("RejectJoinRequest").AllowAfterTrial();
    }

    public static void MapJoining(this IEndpointRouteBuilder routes)
    {
        var join = routes.MapGroup("/join").AllowAnonymous().RequireRateLimiting(SignInRateLimit.PolicyName);
        join.MapPost("/preview", PreviewAsync).WithName("PreviewJoin");
        join.MapPost("/account", RequestProofAsync).WithName("PrepareJoinAccount");
        join.MapPost("/phone-code", RequestPhoneCodeAsync).WithName("RequestJoinPhoneCode");
        join.MapPost("/request", ApplyAsync).WithName("RequestJoin");
    }

    private static string Links(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/join-links";

    private static string Requests(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/join-requests";

    private static async Task<Ok<Page<JoinLinkItem>>> ListLinksAsync(
        HttpContext http, JoinLinkService links, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await links.ListAsync(
            http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<JoinMailLimit>> ReadMailLimitAsync(
        HttpContext http, JoinLinkService links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.ReadMailLimitAsync(http.GetSession(), cancellationToken));

    private static async Task<Created<CreatedJoinLink>> CreateLinkAsync(
        NewJoinLink input, HttpContext http, JoinLinkService links, CancellationToken cancellationToken)
    {
        var created = await links.CreateAsync(
            http.GetSession(), input, WriteKeys.Read(http.Request, "CreateJoinLink", input), Links(http),
            cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created($"{Links(http)}/{created.Link.Id}", created);
    }

    private static async Task<Ok<JoinLinkItem>> RevokeLinkAsync(
        Guid id, VersionBody body, HttpContext http, JoinLinkService links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.RevokeAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"RevokeJoinLink:{id}", body),
            Links(http), cancellationToken));

    private static async Task<Ok<Page<JoinRequestItem>>> ListRequestsAsync(
        HttpContext http, JoinRequestService requests, CancellationToken cancellationToken, string? search = null,
        JoinRequestStatus? status = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await requests.ListAsync(
            http.GetSession(), new JoinRequestFilter(search, status), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<JoinRequestItem>> ApproveAsync(
        Guid id, VersionBody body, HttpContext http, JoinRequestService requests,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.ApproveAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"ApproveJoinRequest:{id}", body),
            Requests(http), cancellationToken));

    private static async Task<Ok<JoinRequestItem>> RejectAsync(
        Guid id, VersionBody body, HttpContext http, JoinRequestService requests,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.RejectAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"RejectJoinRequest:{id}", body),
            Requests(http), cancellationToken));

    private static async Task<Ok<JoinPreview>> PreviewAsync(
        JoinCode input, JoinService join, CancellationToken cancellationToken) =>
        TypedResults.Ok(await join.PreviewAsync(input.Code, cancellationToken));

    private static async Task<NoContent> RequestProofAsync(
        JoinAccount input, JoinService join, CancellationToken cancellationToken)
    {
        await join.RequestProofAsync(input, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RequestPhoneCodeAsync(
        JoinPhone input, JoinService join, CancellationToken cancellationToken)
    {
        await join.RequestPhoneCodeAsync(input, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> ApplyAsync(
        JoinApplication input, HttpContext http, JoinService join, CancellationToken cancellationToken)
    {
        await join.ApplyAsync(input, http.Features.Get<ActiveSession>(), cancellationToken);
        return TypedResults.NoContent();
    }
}
