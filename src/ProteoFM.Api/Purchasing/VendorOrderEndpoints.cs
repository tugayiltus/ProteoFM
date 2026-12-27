using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Api.Purchasing;

/// <summary>The orders in the portal of a vendor.</summary>
internal static class VendorOrderEndpoints
{
    public static void MapVendorOrders(this IEndpointRouteBuilder organization)
    {
        var orders = organization.MapGroup("/vendor-portal/orders").OpenForVendors();
        orders.MapGet("", ListAsync).WithName("ListVendorPortalOrders");
        orders.MapGet("/{id:guid}", ReadAsync).WithName("GetVendorPortalOrder");
        orders.MapPost("/{id:guid}/updates", AnswerAsync).WithName("AnswerVendorPortalOrder");
    }

    private static async Task<Ok<Page<PortalOrder>>> ListAsync(
        HttpContext http, PurchasePortalService orders, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await orders.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<PortalOrder>> ReadAsync(
        Guid id, HttpContext http, PurchasePortalService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<PortalOrder>> AnswerAsync(
        Guid id, VendorAnswer body, HttpContext http, PurchasePortalService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.AnswerAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AnswerVendorPortalOrder:{id}", body),
            $"/api/v1/orgs/{http.GetSession().TenantId}/vendor-portal/orders/{id}", cancellationToken));
}
