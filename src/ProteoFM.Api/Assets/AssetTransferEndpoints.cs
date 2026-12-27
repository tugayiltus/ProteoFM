using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Assets;

/// <summary>Moving an asset between two sites, which both accept.</summary>
internal static class AssetTransferEndpoints
{
    public static void MapAssetTransfers(this IEndpointRouteBuilder organization)
    {
        var transfers = organization.MapGroup("/asset-transfers");
        transfers.MapGet("", ListAsync).WithName("ListAssetTransfers");
        transfers.MapPost("", RequestAsync).WithName("RequestAssetTransfer");
        transfers.MapGet("/{id:guid}", FindAsync).WithName("GetAssetTransfer");
        transfers.MapPost("/{id:guid}/accept", AcceptAsync).WithName("AcceptAssetTransfer");
        transfers.MapPost("/{id:guid}/refuse", RefuseAsync).WithName("RefuseAssetTransfer");
        transfers.MapPost("/{id:guid}/cancel", CancelAsync).WithName("CancelAssetTransfer");
    }

    private static string Transfers(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/asset-transfers";

    private static async Task<Ok<Page<AssetTransferItem>>> ListAsync(
        HttpContext http, AssetTransferService transfers, CancellationToken cancellationToken, Guid? assetId = null,
        Guid? facilityId = null, AssetTransferStatus? status = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("status", status));
        return TypedResults.Ok(await transfers.ListAsync(
            http.GetSession(), assetId, facilityId, status, new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<AssetTransferItem>> FindAsync(
        Guid id, HttpContext http, AssetTransferService transfers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await transfers.FindAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<AssetTransferItem>> RequestAsync(
        NewAssetTransfer body, HttpContext http, AssetTransferService transfers, CancellationToken cancellationToken)
    {
        var added = await transfers.RequestAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "RequestAssetTransfer", body), Transfers(http),
            cancellationToken);
        return TypedResults.Created($"{Transfers(http)}/{added.Id}", added);
    }

    private static async Task<Ok<AssetTransferItem>> AcceptAsync(
        Guid id, TransferAcceptance body, HttpContext http, AssetTransferService transfers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await transfers.AcceptAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AcceptAssetTransfer:{id}", body), Transfers(http),
            cancellationToken));

    private static async Task<Ok<AssetTransferItem>> RefuseAsync(
        Guid id, TransferClosing body, HttpContext http, AssetTransferService transfers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await transfers.RefuseAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"RefuseAssetTransfer:{id}", body), Transfers(http),
            cancellationToken));

    private static async Task<Ok<AssetTransferItem>> CancelAsync(
        Guid id, TransferClosing body, HttpContext http, AssetTransferService transfers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await transfers.CancelAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"CancelAssetTransfer:{id}", body), Transfers(http),
            cancellationToken));
}
