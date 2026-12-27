using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Trials;
using ProteoFM.Api.WorkOrders;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Inspections;

internal static class ResultLinkEndpoints
{
    /// <summary>A code, with room around it.</summary>
    private const int LargestLookup = 2_000;

    public static void MapResultLinks(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/inspections/{id:guid}/result-links", ListAsync).WithName("ListResultLinks");
        organization.MapPost("/inspections/{id:guid}/result-links", CreateAsync).WithName("CreateResultLink");
        var links = organization.MapGroup("/result-links");
        links.MapGet("/{id:guid}/openings", ListOpeningsAsync).WithName("ListResultLinkOpenings");
        links.MapPost("/{id:guid}/revoke", RevokeAsync).WithName("RevokeResultLink").AllowAfterTrial();
    }

    /// <summary>What works without an account. The code never stands in an address, because addresses are logged.</summary>
    public static void MapSharedResults(this IEndpointRouteBuilder routes)
    {
        var results = routes.MapGroup("/guest/results").AllowAnonymous().AddEndpointFilter(NeverKeepAsync)
            .RequireRateLimiting(GuestRateLimit.Read).WithMetadata(new RequestSizeLimitAttribute(LargestLookup));
        results.MapPost("/open", OpenAsync).WithName("OpenSharedResult");
        results.MapPost("/print", PrintAsync).WithName("PrintSharedResult")
            .Produces<byte[]>(contentType: InspectionPdf.ContentType);
    }

    private static ValueTask<object?> NeverKeepAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(invocation);
    }

    private static string Links(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/result-links";

    private static async Task<Ok<Page<ResultLinkItem>>> ListAsync(
        Guid id, HttpContext http, ResultLinkService links, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await links.ListAsync(http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<ResultLinkOpeningItem>>> ListOpeningsAsync(
        Guid id, HttpContext http, ResultLinkService links, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await links.ListOpeningsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<CreatedResultLink>> CreateAsync(
        Guid id, NewResultLink input, HttpContext http, ResultLinkService links, CancellationToken cancellationToken)
    {
        var created = await links.CreateAsync(
            http.GetSession(), id, input, WriteKeys.Read(http.Request, $"CreateResultLink:{id}", input), Links(http),
            cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created($"{Links(http)}/{created.Link.Id}", created);
    }

    private static async Task<Ok<ResultLinkItem>> RevokeAsync(
        Guid id, VersionBody body, HttpContext http, ResultLinkService links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.RevokeAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"RevokeResultLink:{id}", body), Links(http),
            cancellationToken));

    private static async Task<Ok<SharedResult>> OpenAsync(
        ResultCode input, SharedResultService results, CancellationToken cancellationToken) =>
        TypedResults.Ok(await results.OpenAsync(input, cancellationToken));

    private static async Task<FileContentHttpResult> PrintAsync(
        ResultPrint input, SharedResultService results, CancellationToken cancellationToken)
    {
        var file = await results.PrintAsync(input, cancellationToken);
        return TypedResults.File(file.Content, InspectionPdf.ContentType, file.Name);
    }
}
