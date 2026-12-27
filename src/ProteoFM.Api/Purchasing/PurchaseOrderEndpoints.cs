using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Reports;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Api.Purchasing;

/// <summary>Orders, their versions and what arrives for them.</summary>
internal static class PurchaseOrderEndpoints
{
    public static void MapPurchaseOrders(this IEndpointRouteBuilder organization)
    {
        var orders = organization.MapGroup("/purchase-orders");
        orders.MapGet("", ListAsync).WithName("ListPurchaseOrders");
        orders.MapPost("", CreateAsync).WithName("CreatePurchaseOrder");
        orders.MapGet("/{id:guid}", ReadAsync).WithName("GetPurchaseOrder");
        orders.MapPut("/{id:guid}", ChangeAsync).WithName("ChangePurchaseOrder");
        orders.MapPost("/{id:guid}/submit", SubmitAsync).WithName("SubmitPurchaseOrder");
        orders.MapPost("/{id:guid}/approve", ApproveAsync).WithName("ApprovePurchaseOrder");
        orders.MapPost("/{id:guid}/reject", RejectAsync).WithName("RejectPurchaseOrder");
        orders.MapPost("/{id:guid}/revise", ReviseAsync).WithName("RevisePurchaseOrder");
        orders.MapPost("/{id:guid}/send", SendAsync).WithName("SendPurchaseOrder");
        orders.MapPost("/{id:guid}/vendor-answer", RecordAnswerAsync).WithName("RecordPurchaseOrderAnswer");
        orders.MapPost("/{id:guid}/cancel", CancelAsync).WithName("CancelPurchaseOrder");
        orders.MapPost("/{id:guid}/receive", ReceiveAsync).WithName("ReceivePurchaseOrder");

        var receipts = organization.MapGroup("/purchase-receipts/{id:guid}");
        receipts.MapPost("/return", ReturnAsync).WithName("ReturnPurchaseReceipt");
        receipts.MapPost("/reverse", ReverseAsync).WithName("ReversePurchaseReceipt");
    }

    private static string Orders(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/purchase-orders";

    private static async Task<Ok<Page<PurchaseOrderItem>>> ListAsync(
        HttpContext http, PurchaseOrderReader orders, CancellationToken cancellationToken, PurchaseOrderState? state = null,
        Guid? facilityId = null, Guid? vendorId = null, Guid? queueId = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await orders.ListAsync(
            http.GetSession(), new PurchaseOrderFilter(state, facilityId, vendorId, queueId),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<PurchaseOrderDetails>> CreateAsync(
        NewPurchaseOrder body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken)
    {
        var created = await orders.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreatePurchaseOrder", body), Orders(http),
            cancellationToken);
        return TypedResults.Created($"{Orders(http)}/{created.Order.Id}", created);
    }

    private static async Task<Ok<PurchaseOrderDetails>> ReadAsync(
        Guid id, HttpContext http, PurchaseOrderReader orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> ChangeAsync(
        Guid id, PurchaseOrderChange body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.ChangeAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ChangePurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> SubmitAsync(
        Guid id, VersionBody body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.SubmitAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"SubmitPurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> ApproveAsync(
        Guid id, VersionBody body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.ApproveAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"ApprovePurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> RejectAsync(
        Guid id, PurchaseOrderReason body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.RejectAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"RejectPurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> ReviseAsync(
        Guid id, VersionBody body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.ReviseAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"RevisePurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> SendAsync(
        Guid id, VersionBody body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.SendAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"SendPurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> RecordAnswerAsync(
        Guid id, VendorAnswer body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.RecordAnswerAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"RecordPurchaseOrderAnswer:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> CancelAsync(
        Guid id, PurchaseOrderReason body, HttpContext http, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        TypedResults.Ok(await orders.CancelAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"CancelPurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> ReceiveAsync(
        Guid id, NewPurchaseReceipt body, HttpContext http, PurchaseReceiptService receipts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await receipts.ReceiveAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ReceivePurchaseOrder:{id}", body), $"{Orders(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> ReturnAsync(
        Guid id, NewPurchaseReturn body, HttpContext http, PurchaseReceiptService receipts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await receipts.ReturnAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ReturnPurchaseReceipt:{id}", body), Orders(http),
            cancellationToken));

    private static async Task<Ok<PurchaseOrderDetails>> ReverseAsync(
        Guid id, PurchaseOrderReason body, HttpContext http, PurchaseReceiptService receipts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await receipts.ReverseAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ReversePurchaseReceipt:{id}", body), Orders(http),
            cancellationToken));
}
