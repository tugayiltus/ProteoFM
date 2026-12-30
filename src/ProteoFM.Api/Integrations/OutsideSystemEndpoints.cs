using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ProteoFM.Modules.Integrations;

namespace ProteoFM.Api.Integrations;

/// <summary>
/// The interface for outside systems. The key stands in a header and never in an address, because addresses are logged. No
/// session is read here, so a page in a browser cannot act for somebody and needs no antiforgery token.
/// </summary>
internal static class OutsideSystemEndpoints
{
    public const string KeyHeader = "X-Integration-Key";

    public static void MapOutsideSystems(this IEndpointRouteBuilder routes)
    {
        var integrations = routes.MapGroup("/integrations").AllowAnonymous().DisableAntiforgery()
            .RequireRateLimiting(IntegrationRateLimit.PolicyName).AddEndpointFilter(NeverKeepAsync);
        integrations.MapGet("/connection", ReadConnectionAsync).WithName("GetIntegrationConnection");
        integrations.MapPost("/events", ReceiveAsync).WithName("SendIntegrationEvent");
        integrations.MapPost("/events/compare", CompareAsync).WithName("CompareIntegrationEvents");
    }

    private static ValueTask<object?> NeverKeepAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(invocation);
    }

    private static async Task<Ok<OwnConnection>> ReadConnectionAsync(
        [FromHeader(Name = KeyHeader)] string? key, IntegrationAccess access, CancellationToken cancellationToken) =>
        TypedResults.Ok(await access.DescribeAsync(key, cancellationToken));

    private static async Task<Ok<InboxAnswer>> ReceiveAsync(
        [FromHeader(Name = KeyHeader)] string? key, NewInboxEvent input, InboxService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReceiveAsync(key, input, cancellationToken));

    private static async Task<Ok<InboxDifferences>> CompareAsync(
        [FromHeader(Name = KeyHeader)] string? key, InboxComparison input, InboxService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CompareAsync(key, input, cancellationToken));
}
