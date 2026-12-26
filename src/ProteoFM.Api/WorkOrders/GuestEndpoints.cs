using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkOrders.Guests;

namespace ProteoFM.Api.WorkOrders;

internal static class GuestEndpoints
{
    private const string CodeHeader = "X-Guest-Code";
    private const string SendKeyHeader = "X-Guest-Send-Key";
    private const string AnyType = "application/octet-stream";

    /// <summary>A form has bounded answers, so an anonymous sender needs no more than this.</summary>
    private const int LargestRequest = 200_000;

    /// <summary>A code or a key, with room around it.</summary>
    private const int LargestLookup = 2_000;

    public static void MapGuestLinks(this IEndpointRouteBuilder organization)
    {
        var links = organization.MapGroup("/guest-links");
        links.MapGet("", ListLinksAsync).WithName("ListGuestLinks");
        links.MapGet("/services", ListServicesAsync).WithName("ListGuestServices");
        links.MapPost("", CreateLinkAsync).WithName("CreateGuestLink");
        links.MapPost("/{id:guid}/revoke", RevokeLinkAsync).WithName("RevokeGuestLink").AllowAfterTrial();
    }

    /// <summary>What works without an account. The codes and keys never stand in an address, because addresses are logged.</summary>
    public static void MapGuests(this IEndpointRouteBuilder routes)
    {
        var requests = routes.MapGroup("/guest/requests").AllowAnonymous().AddEndpointFilter(NeverKeepAsync);
        requests.MapPost("/preview", PreviewAsync).WithName("PreviewGuestRequest")
            .RequireRateLimiting(GuestRateLimit.Read).WithMetadata(new RequestSizeLimitAttribute(LargestLookup));
        requests.MapPost("/photos", AddPhotoAsync).WithName("AddGuestPhoto").Accepts<Stream>(AnyType)
            .RequireRateLimiting(GuestRateLimit.Photo);
        requests.MapPost("", CreateAsync).WithName("CreateGuestRequest")
            .RequireRateLimiting(GuestRateLimit.Send).WithMetadata(new RequestSizeLimitAttribute(LargestRequest));
        requests.MapPost("/status", ReadStatusAsync).WithName("GetGuestRequestStatus")
            .RequireRateLimiting(GuestRateLimit.Read).WithMetadata(new RequestSizeLimitAttribute(LargestLookup));
    }

    private static ValueTask<object?> NeverKeepAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(invocation);
    }

    private static string Links(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/guest-links";

    private static async Task<Ok<Page<GuestLinkItem>>> ListLinksAsync(
        HttpContext http, GuestLinkService links, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await links.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<IReadOnlyList<NamedReference>>> ListServicesAsync(
        Guid facilityId, HttpContext http, GuestLinkService links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.ListServicesAsync(http.GetSession(), facilityId, cancellationToken));

    private static async Task<Created<CreatedGuestLink>> CreateLinkAsync(
        NewGuestLink input, HttpContext http, GuestLinkService links, CancellationToken cancellationToken)
    {
        var created = await links.CreateAsync(
            http.GetSession(), input, WriteKeys.Read(http.Request, "CreateGuestLink", input), Links(http),
            cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created($"{Links(http)}/{created.Link.Id}", created);
    }

    private static async Task<Ok<GuestLinkItem>> RevokeLinkAsync(
        Guid id, VersionBody body, HttpContext http, GuestLinkService links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.RevokeAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"RevokeGuestLink:{id}", body), Links(http),
            cancellationToken));

    private static async Task<Ok<GuestPlace>> PreviewAsync(
        GuestCode input, GuestRequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.PreviewAsync(input.Code, cancellationToken));

    private static async Task<Ok<GuestPhoto>> AddPhotoAsync(
        string name, [FromHeader(Name = CodeHeader)] string? code, [FromHeader(Name = SendKeyHeader)] string? sendKey,
        HttpContext http, GuestRequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.AddPhotoAsync(
            code, sendKey, FileEndpoints.ReadUpload(http.Request, name), cancellationToken));

    private static async Task<Ok<GuestReceipt>> CreateAsync(
        NewGuestRequest input, GuestRequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.CreateAsync(input, cancellationToken));

    private static async Task<Ok<GuestRequestStatus>> ReadStatusAsync(
        GuestTrackingKey input, GuestRequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.ReadStatusAsync(input.Key, cancellationToken));
}
