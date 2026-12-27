using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>What technicians ask the planners for, and the decisions about it.</summary>
internal static class SupportRequestEndpoints
{
    public static void MapSupportRequests(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/support-requests", ListAsync).WithName("ListSupportRequests");
        var ofWork = organization.MapGroup("/work-orders/{id:guid}/support-requests");
        ofWork.MapGet("/", ReadAsync).WithName("ListWorkOrderSupportRequests");
        ofWork.MapPost("/", AskAsync).WithName("RequestSupport");
        ofWork.MapPost("/{requestId:guid}/approve", ApproveAsync).WithName("ApproveSupportRequest");
        ofWork.MapPost("/{requestId:guid}/refuse", RefuseAsync).WithName("RefuseSupportRequest");
    }

    private static async Task<Ok<Page<WaitingSupportRequest>>> ListAsync(
        HttpContext http, SupportRequestService service, CancellationToken cancellationToken, Guid? facilityId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<IReadOnlyList<SupportRequestItem>>> ReadAsync(
        Guid id, HttpContext http, SupportRequestService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<SupportRequestItem>> AskAsync(
        Guid id, NewSupportRequest request, HttpContext http, SupportRequestService service,
        CancellationToken cancellationToken) =>
        TypedResults.Created(Address(http, id), await service.AskAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"RequestSupport:{id}", request),
            Address(http, id), cancellationToken));

    private static async Task<Ok<SupportRequestItem>> ApproveAsync(
        Guid id, Guid requestId, SupportApproval approval, HttpContext http, SupportRequestService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ApproveAsync(
            http.GetSession(), id, requestId, approval,
            WriteKeys.Read(http.Request, $"ApproveSupportRequest:{requestId}", approval), Address(http, id),
            cancellationToken));

    private static async Task<Ok<SupportRequestItem>> RefuseAsync(
        Guid id, Guid requestId, SupportRefusal refusal, HttpContext http, SupportRequestService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RefuseAsync(
            http.GetSession(), id, requestId, refusal,
            WriteKeys.Read(http.Request, $"RefuseSupportRequest:{requestId}", refusal), Address(http, id),
            cancellationToken));

    private static string Address(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders/{id}/support-requests";
}
