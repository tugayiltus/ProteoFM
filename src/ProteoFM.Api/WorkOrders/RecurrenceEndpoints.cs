using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>The rule by which a piece of work is made again.</summary>
internal static class RecurrenceEndpoints
{
    public static void MapWorkOrderRecurrence(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/work-orders/{id:guid}/recurrence");
        group.MapGet("/", ReadAsync).WithName("GetWorkOrderRecurrence");
        group.MapPut("/", SetAsync).WithName("SetWorkOrderRecurrence");
        group.MapPost("/stop", StopAsync).WithName("StopWorkOrderRecurrence").AllowAfterTrial();
    }

    private static async Task<Ok<RecurrenceState>> ReadAsync(
        Guid id, HttpContext http, RecurrenceService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<RecurrenceState>> SetAsync(
        Guid id, RecurrenceChange change, HttpContext http, RecurrenceService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.SetAsync(http.GetSession(), id, change, cancellationToken));

    private static async Task<Ok<RecurrenceState>> StopAsync(
        Guid id, WorkOrderStep step, HttpContext http, RecurrenceService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.StopAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"StopWorkOrderRecurrence:{id}", step),
            $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders/{id}/recurrence", cancellationToken));
}
