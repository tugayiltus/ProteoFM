using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Api.Purchasing;

/// <summary>What vendors offer. A catalogue comes in through the imports.</summary>
internal static class SupplierOfferEndpoints
{
    public static void MapSupplierOffers(this IEndpointRouteBuilder organization)
    {
        var offers = organization.MapGroup("/supplier-offers");
        offers.MapGet("", ListAsync).WithName("ListSupplierOffers");
        offers.MapPost("", CreateAsync).WithName("CreateSupplierOffer");
        offers.MapPost("/{id:guid}/withdraw", WithdrawAsync).WithName("WithdrawSupplierOffer");

        organization.MapGet("/purchase-comparisons", CompareAsync).WithName("ComparePurchasePrices");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/supplier-offers";

    private static async Task<Ok<Page<SupplierOfferItem>>> ListAsync(
        HttpContext http, SupplierOfferService offers, CancellationToken cancellationToken, Guid? vendorId = null,
        Guid? partId = null, bool? isWithdrawn = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await offers.ListAsync(
            http.GetSession(), new SupplierOfferFilter(vendorId, partId, isWithdrawn), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Created<SupplierOfferItem>> CreateAsync(
        NewSupplierOffer body, HttpContext http, SupplierOfferService offers, CancellationToken cancellationToken)
    {
        var created = await offers.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreateSupplierOffer", body), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<SupplierOfferItem>> WithdrawAsync(
        Guid id, VersionBody body, HttpContext http, SupplierOfferService offers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await offers.WithdrawAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"WithdrawSupplierOffer:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<PurchaseComparison>> CompareAsync(
        Guid facilityId, Guid partId, decimal quantity, HttpContext http, SupplierOfferService offers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await offers.CompareAsync(http.GetSession(), facilityId, partId, quantity, cancellationToken));
}
