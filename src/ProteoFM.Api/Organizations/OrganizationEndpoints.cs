using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Api.Organizations;

/// <summary>The organization that a person works in and what the person may do there.</summary>
internal static class OrganizationEndpoints
{
    public static void MapOrganization(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("", GetAsync).WithName("GetOrganization");
        organization.MapGet("/access", GetAccessAsync).WithName("GetOrganizationAccess");
    }

    private static async Task<Ok<AccountOrganization>> GetAsync(
        HttpContext http, OrganizationReader organizations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await organizations.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<IReadOnlyList<PermissionScope>>> GetAccessAsync(
        HttpContext http, OrganizationReader organizations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await organizations.ReadAccessAsync(http.GetSession(), cancellationToken));
}
