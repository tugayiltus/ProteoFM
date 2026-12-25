using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>The queue of requests that wait for a decision, and the two decisions.</summary>
internal static class ApprovalEndpoints
{
    public static void MapApprovals(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/approvals", ListAsync).WithName("ListApprovals");
        organization.MapPost("/work-orders/{id:guid}/approve", ApproveAsync).WithName("ApproveWorkOrder");
        organization.MapPost("/work-orders/{id:guid}/reject", RejectAsync).WithName("RejectWorkOrder");
    }

    private static string Address(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders/{id}";

    private static async Task<Ok<Page<ApprovalItem>>> ListAsync(
        HttpContext http, ApprovalService approvals, CancellationToken cancellationToken, string? search = null,
        Guid? facilityId = null, Guid? categoryId = null, DateTimeOffset? createdBefore = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await approvals.ListAsync(
            http.GetSession(), new ApprovalFilter(search, facilityId, categoryId, createdBefore?.ToUniversalTime()),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<WorkOrderState>> ApproveAsync(
        Guid id, Approval approval, HttpContext http, ApprovalService approvals, CancellationToken cancellationToken) =>
        TypedResults.Ok(await approvals.ApproveAsync(
            http.GetSession(), id, approval, WriteKeys.Read(http.Request, $"ApproveWorkOrder:{id}", approval),
            Address(http, id), cancellationToken));

    private static async Task<Ok<WorkOrderState>> RejectAsync(
        Guid id, Rejection rejection, HttpContext http, ApprovalService approvals, CancellationToken cancellationToken) =>
        TypedResults.Ok(await approvals.RejectAsync(
            http.GetSession(), id, rejection, WriteKeys.Read(http.Request, $"RejectWorkOrder:{id}", rejection),
            Address(http, id), cancellationToken));
}
