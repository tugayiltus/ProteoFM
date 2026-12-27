using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Reports;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Api.Purchasing;

/// <summary>The queues, the requests in them and what a job still needs.</summary>
internal static class PurchaseRequestEndpoints
{
    public static void MapPurchaseRequests(this IEndpointRouteBuilder organization)
    {
        var queues = organization.MapGroup("/purchase-queues");
        queues.MapGet("", ListQueuesAsync).WithName("ListPurchaseQueues");
        queues.MapPost("", CreateQueueAsync).WithName("CreatePurchaseQueue");
        queues.MapPut("/{id:guid}", UpdateQueueAsync).WithName("UpdatePurchaseQueue");

        var requests = organization.MapGroup("/purchase-requests");
        requests.MapGet("", ListAsync).WithName("ListPurchaseRequests");
        requests.MapPost("", CreateAsync).WithName("CreatePurchaseRequest");
        requests.MapPost("/{id:guid}/cancel", CancelAsync).WithName("CancelPurchaseRequest");

        organization.MapGet("/work-orders/{id:guid}/purchase-needs", ReadNeedsAsync).WithName("GetWorkOrderPurchaseNeeds");
    }

    private static string Queues(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/purchase-queues";

    private static string Requests(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/purchase-requests";

    private static async Task<Ok<Page<PurchaseQueueItem>>> ListQueuesAsync(
        HttpContext http, PurchaseQueueService queues, CancellationToken cancellationToken, Guid? facilityId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await queues.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<PurchaseQueueItem>> CreateQueueAsync(
        NewPurchaseQueueContent body, HttpContext http, PurchaseQueueService queues, CancellationToken cancellationToken)
    {
        var created = await queues.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreatePurchaseQueue", body), Queues(http),
            cancellationToken);
        return TypedResults.Created($"{Queues(http)}/{created.Id}", created);
    }

    private static async Task<Ok<PurchaseQueueItem>> UpdateQueueAsync(
        Guid id, PurchaseQueueUpdate body, HttpContext http, PurchaseQueueService queues,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await queues.UpdateAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"UpdatePurchaseQueue:{id}", body),
            $"{Queues(http)}/{id}", cancellationToken));

    private static async Task<Ok<Page<PurchaseRequestItem>>> ListAsync(
        HttpContext http, PurchaseRequestService requests, CancellationToken cancellationToken,
        PurchaseRequestState? state = null, Guid? facilityId = null, Guid? queueId = null, Guid? partId = null,
        Guid? workOrderId = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await requests.ListAsync(
            http.GetSession(), new PurchaseRequestFilter(state, facilityId, queueId, partId, workOrderId),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<PurchaseRequestItem>> CreateAsync(
        NewPurchaseRequest body, HttpContext http, PurchaseRequestService requests, CancellationToken cancellationToken)
    {
        var created = await requests.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreatePurchaseRequest", body), Requests(http),
            cancellationToken);
        return TypedResults.Created($"{Requests(http)}/{created.Id}", created);
    }

    private static async Task<Ok<PurchaseRequestItem>> CancelAsync(
        Guid id, PurchaseRequestCancellation body, HttpContext http, PurchaseRequestService requests,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.CancelAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"CancelPurchaseRequest:{id}", body),
            $"{Requests(http)}/{id}", cancellationToken));

    private static async Task<Ok<IReadOnlyList<PurchaseNeed>>> ReadNeedsAsync(
        Guid id, HttpContext http, PurchaseRequestService requests, CancellationToken cancellationToken) =>
        TypedResults.Ok(await requests.ReadNeedsAsync(http.GetSession(), id, cancellationToken));
}
