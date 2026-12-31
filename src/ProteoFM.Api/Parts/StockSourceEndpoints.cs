using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Parts;

/// <summary>Which other system keeps the quantities of a store or a part, and its lists.</summary>
internal static class StockSourceEndpoints
{
    public static void MapStockSources(this IEndpointRouteBuilder organization)
    {
        var sources = organization.MapGroup("/stock-sources");
        sources.MapGet("", ListAsync).WithName("ListStockSources");
        sources.MapPost("", CreateAsync).WithName("CreateStockSource");
        sources.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteStockSource");
        sources.MapPost("/{id:guid}/reconciliations", ReconcileAsync).WithName("ReconcileStockSource");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/stock-sources";

    private static async Task<Ok<Page<StockSourceItem>>> ListAsync(
        HttpContext http, StockSourceService sources, CancellationToken cancellationToken, Guid? warehouseId = null,
        Guid? partId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await sources.ListAsync(
            http.GetSession(), warehouseId, partId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<StockSourceItem>> CreateAsync(
        NewStockSource body, HttpContext http, StockSourceService sources, CancellationToken cancellationToken)
    {
        var created = await sources.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreateStockSource", body), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<NoContent> DeleteAsync(
        Guid id, HttpContext http, StockSourceService sources, CancellationToken cancellationToken)
    {
        await sources.DeleteAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<StockReconciliationResult>> ReconcileAsync(
        Guid id, StockReconciliation body, HttpContext http, StockSourceService sources,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await sources.ReconcileAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ReconcileStockSource:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));
}
