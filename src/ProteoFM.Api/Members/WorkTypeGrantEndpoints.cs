using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Members;

/// <summary>Which members are limited to which work types.</summary>
internal static class WorkTypeGrantEndpoints
{
    public static void MapWorkTypeGrants(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/work-type-grants", ListAsync).WithName("ListWorkTypeGrants");
        organization.MapPut("/work-type-grants/{memberId:guid}", SetAsync).WithName("SetWorkTypeGrants").AllowAfterTrial();
    }

    private static async Task<Ok<Page<MemberWorkTypes>>> ListAsync(
        HttpContext http, WorkTypeGrantService grants, CancellationToken cancellationToken, string? search = null,
        Guid? workTypeId = null, bool? limited = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await grants.ListAsync(
            http.GetSession(), new MemberWorkTypeFilter(search, workTypeId, limited), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<MemberWorkTypes>> SetAsync(
        Guid memberId, WorkTypeGrantChange change, HttpContext http, WorkTypeGrantService grants,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await grants.SetAsync(
            http.GetSession(), memberId, change,
            WriteKeys.Read(http.Request, $"SetWorkTypeGrants:{memberId}", change),
            $"/api/v1/orgs/{http.GetSession().TenantId}/work-type-grants", cancellationToken));
}
