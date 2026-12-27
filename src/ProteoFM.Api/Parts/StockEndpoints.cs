using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Parts;

internal static class StockEndpoints
{
    public static void MapStock(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/stock");
        group.MapGet("", ListAsync).WithName("ListStock");
        group.MapGet("/movements", ListMovementsAsync).WithName("ListStockMovements");
        group.MapPost("/receive", ReceiveAsync).WithName("ReceiveStock");
        group.MapPost("/transfer", TransferAsync).WithName("TransferStock");
        group.MapPost("/count", CountAsync).WithName("CountStock");
        group.MapGet("/reservations", ListReservationsAsync).WithName("ListStockReservations");
        group.MapPost("/reserve", ReserveAsync).WithName("ReserveStock");
        group.MapPost("/reservations/{id:guid}/release", ReleaseAsync).WithName("ReleaseStock");
        group.MapPost("/issue", IssueAsync).WithName("IssueStock");
        group.MapPost("/return", ReturnAsync).WithName("ReturnStock");

        var work = organization.MapGroup("/work-orders/{id:guid}/parts");
        work.MapGet("", ReadWorkAsync).WithName("GetWorkOrderParts");
        work.MapPut("/{partId:guid}", SetNeedAsync).WithName("SetWorkOrderPart");
    }

    private static string Ledger(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/stock/movements";

    private static string Reservations(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/stock/reservations";

    private static async Task<Ok<Page<StockItem>>> ListAsync(
        HttpContext http, StockQueries stock, CancellationToken cancellationToken, Guid? partId = null,
        Guid? facilityId = null, Guid? warehouseId = null, Guid? binId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await stock.ListAsync(
            http.GetSession(), new StockFilter(partId, facilityId, warehouseId, binId), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<Page<StockMovementItem>>> ListMovementsAsync(
        HttpContext http, StockQueries stock, CancellationToken cancellationToken, Guid? partId = null,
        Guid? facilityId = null, Guid? warehouseId = null, Guid? binId = null, Guid? workOrderId = null,
        StockMovementKind? kind = null, DateTimeOffset? from = null, DateTimeOffset? until = null, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("kind", kind));
        return TypedResults.Ok(await stock.ListMovementsAsync(
            http.GetSession(), new MovementFilter(partId, facilityId, warehouseId, binId, workOrderId, kind, from, until),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<StockChange>> ReceiveAsync(
        StockReceipt body, HttpContext http, StockService stock, CancellationToken cancellationToken) =>
        TypedResults.Ok(await stock.ReceiveAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "ReceiveStock", body), Ledger(http),
            cancellationToken));

    private static async Task<Ok<StockChange>> TransferAsync(
        StockTransfer body, HttpContext http, StockService stock, CancellationToken cancellationToken) =>
        TypedResults.Ok(await stock.TransferAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "TransferStock", body), Ledger(http),
            cancellationToken));

    private static async Task<Ok<StockChange>> CountAsync(
        StockCount body, HttpContext http, StockService stock, CancellationToken cancellationToken) =>
        TypedResults.Ok(await stock.CountAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CountStock", body), Ledger(http), cancellationToken));

    private static async Task<Ok<Page<ReservationItem>>> ListReservationsAsync(
        HttpContext http, WorkPartService parts, CancellationToken cancellationToken, Guid? workOrderId = null,
        Guid? partId = null, Guid? warehouseId = null, bool? isOpen = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await parts.ListReservationsAsync(
            http.GetSession(), new ReservationFilter(workOrderId, partId, warehouseId, isOpen),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<ReservationItem>> ReserveAsync(
        NewReservation body, HttpContext http, WorkPartService parts, CancellationToken cancellationToken)
    {
        var created = await parts.ReserveAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "ReserveStock", body), Reservations(http),
            cancellationToken);
        return TypedResults.Created($"{Reservations(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ReservationItem>> ReleaseAsync(
        Guid id, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.ReleaseAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"ReleaseStock:{id}", id), Reservations(http),
            cancellationToken));

    private static async Task<Ok<StockChange>> IssueAsync(
        StockIssue body, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.IssueAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "IssueStock", body), Ledger(http), cancellationToken));

    private static async Task<Ok<StockChange>> ReturnAsync(
        StockReturn body, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.ReturnAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "ReturnStock", body), Ledger(http), cancellationToken));

    private static async Task<Ok<WorkParts>> ReadWorkAsync(
        Guid id, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<WorkParts>> SetNeedAsync(
        Guid id, Guid partId, PartNeedChange body, HttpContext http, WorkPartService parts,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.SetNeedAsync(
            http.GetSession(), id, partId, body, WriteKeys.Read(http.Request, $"SetWorkOrderPart:{id}:{partId}", body),
            $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders/{id}/parts", cancellationToken));
}
