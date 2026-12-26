using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Members;

internal static class MemberEndpoints
{
    public static void MapMembers(this IEndpointRouteBuilder organization)
    {
        var members = organization.MapGroup("/members");
        members.MapGet("", ListAsync).WithName("ListMembers");
        members.MapPut("/{id:guid}/roles", SetRolesAsync).WithName("SetMemberRoles").AllowAfterTrial();
        members.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateMember").AllowAfterTrial();
        members.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateMember");
        members.MapPost("/{id:guid}/hand-over", HandOverAsync).WithName("HandOverAdministration").AllowAfterTrial();
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/members";

    private static async Task<Ok<Page<MemberItem>>> ListAsync(
        HttpContext http, MemberService members, CancellationToken cancellationToken, string? search = null,
        Role? role = null, Guid? facilityId = null, Guid? worksIn = null, bool? active = null, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await members.ListAsync(
            http.GetSession(), new MemberFilter(search, role, facilityId, worksIn, active),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<MemberItem>> SetRolesAsync(
        Guid id, RoleChange change, HttpContext http, MemberService members, CancellationToken cancellationToken) =>
        TypedResults.Ok(await members.SetRolesAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"SetMemberRoles:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<MemberItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, MemberService members, CancellationToken cancellationToken) =>
        TypedResults.Ok(await members.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateMember:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<MemberItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, MemberService members, CancellationToken cancellationToken) =>
        TypedResults.Ok(await members.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateMember:{id}", body), Collection(http), cancellationToken));

    private static async Task<NoContent> HandOverAsync(
        Guid id, VersionBody body, HttpContext http, AdministrationHandover handover,
        CancellationToken cancellationToken)
    {
        await handover.HandOverAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"HandOverAdministration:{id}", body),
            Collection(http), cancellationToken);
        return TypedResults.NoContent();
    }
}
