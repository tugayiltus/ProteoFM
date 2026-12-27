using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>The filters that the signed-in person keeps for the list of the work.</summary>
internal static class SavedFilterEndpoints
{
    public static void MapSavedFilters(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/saved-filters", ListAsync).WithName("ListSavedFilters");
        organization.MapPost("/saved-filters", CreateAsync).WithName("CreateSavedFilter").AllowAfterTrial();
        organization.MapPut("/saved-filters/{id:guid}", UpdateAsync).WithName("UpdateSavedFilter").AllowAfterTrial();
        organization.MapDelete("/saved-filters/{id:guid}", DeleteAsync).WithName("DeleteSavedFilter").AllowAfterTrial();
    }

    private static async Task<Ok<Page<SavedFilterItem>>> ListAsync(
        HttpContext http, SavedFilterService service, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<SavedFilterItem>> CreateAsync(
        NewSavedFilter filter, HttpContext http, SavedFilterService service, CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(
            http.GetSession(), filter, WriteKeys.Read(http.Request, "CreateSavedFilter", filter), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<SavedFilterItem>> UpdateAsync(
        Guid id, SavedFilterChange change, HttpContext http, SavedFilterService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateSavedFilter:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<NoContent> DeleteAsync(
        Guid id, int version, HttpContext http, SavedFilterService service, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(http.GetSession(), id, version, cancellationToken);
        return TypedResults.NoContent();
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/saved-filters";
}
