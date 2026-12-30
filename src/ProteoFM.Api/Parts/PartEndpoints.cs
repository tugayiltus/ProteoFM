using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Api.Parts;

internal static class PartEndpoints
{
    public static void MapParts(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/parts");
        group.MapGet("", ListAsync).WithName("ListParts");
        group.MapPost("", CreateAsync).WithName("CreatePart");
        group.MapGet("/lookup", LookupAsync).WithName("LookupPart");
        group.MapGet("/groups", GroupAsync).WithName("ListPartGroups");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetPart");
        group.MapGet("/{id:guid}/supply", GetSupplyAsync).WithName("GetPartSupply");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdatePart");
        group.MapPost("/{id:guid}/equivalents", AddEquivalentAsync).WithName("AddPartEquivalent");
        group.MapDelete("/{id:guid}/equivalents/{equivalentId:guid}", RemoveEquivalentAsync)
            .WithName("RemovePartEquivalent");
        group.MapPost("/{id:guid}/assets", AddAssetAsync).WithName("AddPartAsset");
        group.MapDelete("/{id:guid}/assets/{assetId:guid}", RemoveAssetAsync).WithName("RemovePartAsset");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/parts";

    private static async Task<Ok<Page<PartItem>>> ListAsync(
        HttpContext http, PartService parts, CancellationToken cancellationToken, string? search = null,
        string? category = null, string? supplier = null, Guid? warehouseId = null, Guid? binId = null,
        Guid? assetId = null, bool? isActive = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await parts.ListAsync(
            http.GetSession(), new PartFilter(search, category, supplier, warehouseId, binId, assetId, isActive),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<PartGroup>>> GroupAsync(
        PartGrouping by, HttpContext http, PartService parts, CancellationToken cancellationToken, string? search = null,
        bool? isActive = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("by", by));
        return TypedResults.Ok(await parts.GroupAsync(
            http.GetSession(), by, new PartFilter(search, IsActive: isActive), new PageRequest(page, pageSize),
            cancellationToken));
    }

    /// <summary>A scanner asks here. It is a question and never a movement.</summary>
    private static async Task<Ok<PartItem>> LookupAsync(
        HttpContext http, PartService parts, CancellationToken cancellationToken, string? code = null) =>
        TypedResults.Ok(await parts.LookupAsync(http.GetSession(), code, cancellationToken));

    private static async Task<Ok<PartDetails>> GetAsync(
        Guid id, HttpContext http, PartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<PartSupplyDetails>> GetSupplyAsync(
        Guid id, HttpContext http, PartSupplyService supply, CancellationToken cancellationToken, Guid? warehouseId = null,
        decimal? quantity = null) =>
        TypedResults.Ok(await supply.GetAsync(http.GetSession(), id, warehouseId, quantity, cancellationToken));

    private static async Task<Created<PartDetails>> CreateAsync(
        PartContent body, HttpContext http, PartService parts, CancellationToken cancellationToken)
    {
        var created = await parts.CreateAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CreatePart", body), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Part.Id}", created);
    }

    private static async Task<Ok<PartDetails>> UpdateAsync(
        Guid id, PartChange body, HttpContext http, PartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.UpdateAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"UpdatePart:{id}", body), Collection(http),
            cancellationToken));

    private static async Task<Ok<PartDetails>> AddEquivalentAsync(
        Guid id, NewEquivalent body, HttpContext http, PartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.AddEquivalentAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AddPartEquivalent:{id}", body),
            Collection(http), cancellationToken));

    private static async Task<Ok<PartDetails>> RemoveEquivalentAsync(
        Guid id, Guid equivalentId, HttpContext http, PartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.RemoveEquivalentAsync(http.GetSession(), id, equivalentId, cancellationToken));

    private static async Task<Ok<PartDetails>> AddAssetAsync(
        Guid id, NewPartAsset body, HttpContext http, PartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.AddAssetAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AddPartAsset:{id}", body), Collection(http),
            cancellationToken));

    private static async Task<Ok<PartDetails>> RemoveAssetAsync(
        Guid id, Guid assetId, HttpContext http, PartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.RemoveAssetAsync(http.GetSession(), id, assetId, cancellationToken));
}
