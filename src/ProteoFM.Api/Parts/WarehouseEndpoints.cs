using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Parts;

internal static class WarehouseEndpoints
{
    public static void MapWarehouses(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/warehouses");
        group.MapGet("", ListAsync).WithName("ListWarehouses");
        group.MapPost("", CreateAsync).WithName("CreateWarehouse");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateWarehouse");
        group.MapGet("/{id:guid}/bins", ListBinsAsync).WithName("ListBins");
        group.MapPost("/{id:guid}/bins", CreateBinAsync).WithName("CreateBin");
        group.MapPut("/{id:guid}/bins/{binId:guid}", UpdateBinAsync).WithName("UpdateBin");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/warehouses";

    private static async Task<Ok<Page<WarehouseItem>>> ListAsync(
        HttpContext http, WarehouseService warehouses, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? isActive = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await warehouses.ListAsync(
            http.GetSession(), facilityId, isActive, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<WarehouseItem>> CreateAsync(
        NewWarehouse body, HttpContext http, WarehouseService warehouses, CancellationToken cancellationToken)
    {
        var created = await warehouses.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreateWarehouse", body), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<WarehouseItem>> UpdateAsync(
        Guid id, WarehouseChange body, HttpContext http, WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await warehouses.UpdateAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"UpdateWarehouse:{id}", body), Collection(http),
            cancellationToken));

    private static async Task<Ok<Page<BinItem>>> ListBinsAsync(
        Guid id, HttpContext http, WarehouseService warehouses, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await warehouses.ListBinsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<BinItem>> CreateBinAsync(
        Guid id, NewBin body, HttpContext http, WarehouseService warehouses, CancellationToken cancellationToken)
    {
        var collection = $"{Collection(http)}/{id}/bins";
        var created = await warehouses.CreateBinAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"CreateBin:{id}", body), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<BinItem>> UpdateBinAsync(
        Guid id, Guid binId, BinChange body, HttpContext http, WarehouseService warehouses,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await warehouses.UpdateBinAsync(
            http.GetSession(), id, binId, body, WriteKeys.Read(http.Request, $"UpdateBin:{binId}", body),
            $"{Collection(http)}/{id}/bins", cancellationToken));
}
