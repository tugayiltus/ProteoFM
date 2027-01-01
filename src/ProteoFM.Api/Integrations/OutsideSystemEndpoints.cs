using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Machines;
using ProteoFM.Modules.Telemetry;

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
        var datasets = routes.MapGroup("/analytics/datasets").AllowAnonymous().DisableAntiforgery()
            .RequireRateLimiting(IntegrationRateLimit.PolicyName).AddEndpointFilter(NeverKeepAsync);
        datasets.MapGet("", DescribeDatasetsAsync).WithName("ListDatasets");
        datasets.MapGet("/{id}/rows", ReadRowsAsync).WithName("ListDatasetRows");
        integrations.MapGet("/connection", ReadConnectionAsync).WithName("GetIntegrationConnection");
        integrations.MapPost("/events", ReceiveAsync).WithName("SendIntegrationEvent");
        integrations.MapPost("/events/compare", CompareAsync).WithName("CompareIntegrationEvents");
        integrations.MapPost("/samples", ReceiveSamplesAsync).WithName("SendSamples");
        integrations.MapPost("/samples/check", CheckSamplesAsync).WithName("CheckSamples");
        integrations.MapPost("/machine-events", ReceiveMachineEventsAsync).WithName("SendMachineEvents");
    }

    private static ValueTask<object?> NeverKeepAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        invocation.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(invocation);
    }

    private static async Task<Ok<OwnConnection>> ReadConnectionAsync(
        [FromHeader(Name = KeyHeader)] string? key, IntegrationAccess access, CancellationToken cancellationToken) =>
        TypedResults.Ok(await access.DescribeAsync(key, cancellationToken));

    private static async Task<Ok<DatasetOverview>> DescribeDatasetsAsync(
        [FromHeader(Name = KeyHeader)] string? key, DatasetService service, CancellationToken cancellationToken,
        string? language = null) =>
        TypedResults.Ok(await service.DescribeAsync(key, language, cancellationToken));

    private static async Task<Ok<DatasetPage>> ReadRowsAsync(
        [FromHeader(Name = KeyHeader)] string? key, string id, DatasetService service, CancellationToken cancellationToken,
        DateOnly? from = null, DateOnly? to = null, Guid? facilityId = null, string? language = null, string? cursor = null,
        string? since = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ReadAsync(
            key, id, new DatasetQuestion(from, to, facilityId, language, cursor, since, pageSize), cancellationToken));

    private static async Task<Ok<InboxAnswer>> ReceiveAsync(
        [FromHeader(Name = KeyHeader)] string? key, NewInboxEvent input, InboxService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReceiveAsync(key, input, cancellationToken));

    private static async Task<Ok<InboxDifferences>> CompareAsync(
        [FromHeader(Name = KeyHeader)] string? key, InboxComparison input, InboxService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CompareAsync(key, input, cancellationToken));

    private static async Task<Ok<SampleAnswer>> ReceiveSamplesAsync(
        [FromHeader(Name = KeyHeader)] string? key, NewSamples input, SampleService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReceiveAsync(key, input, cancellationToken));

    private static async Task<Ok<SampleAnswer>> CheckSamplesAsync(
        [FromHeader(Name = KeyHeader)] string? key, NewSamples input, SampleService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CheckAsync(key, input, cancellationToken));

    private static async Task<Ok<MachineEventAnswer>> ReceiveMachineEventsAsync(
        [FromHeader(Name = KeyHeader)] string? key, NewMachineEvents input, MachineEventService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReceiveAsync(key, input, cancellationToken));
}
