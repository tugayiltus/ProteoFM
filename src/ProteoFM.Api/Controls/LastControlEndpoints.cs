using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Controls;

/// <summary>The controls that somebody else makes after work was finished.</summary>
internal static class LastControlEndpoints
{
    public static void MapLastControls(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/last-controls", ListAsync).WithName("ListLastControls");
        organization.MapPost("/last-controls/{id:guid}/assign", AssignAsync).WithName("AssignLastControl");
        organization.MapGet("/work-orders/{id:guid}/last-controls", ReadHistoryAsync).WithName("ListLastControlsOfWork");
    }

    private static async Task<Ok<Page<LastControlItem>>> ListAsync(
        HttpContext http, LastControlReader controls, CancellationToken cancellationToken, Guid? facilityId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await controls.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<LastControlItem>> AssignAsync(
        Guid id, LastControlAssignment request, HttpContext http, LastControlService controls,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await controls.AssignAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"AssignLastControl:{id}", request),
            $"/api/v1/orgs/{http.GetSession().TenantId}/last-controls/{id}", cancellationToken));

    private static async Task<Ok<IReadOnlyList<LastControlItem>>> ReadHistoryAsync(
        Guid id, HttpContext http, LastControlReader controls, CancellationToken cancellationToken) =>
        TypedResults.Ok(await controls.ReadHistoryAsync(http.GetSession(), id, cancellationToken));
}
