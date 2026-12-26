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
    }

    private static string Ledger(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/stock/movements";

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
}
