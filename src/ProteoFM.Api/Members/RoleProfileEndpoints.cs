using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Members;

/// <summary>The own roles of an organization, and who has them.</summary>
internal static class RoleProfileEndpoints
{
    public static void MapRoleProfiles(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/role-profiles", ListAsync).WithName("ListRoleProfiles");
        organization.MapPost("/role-profiles", CreateAsync).WithName("CreateRoleProfile");
        organization.MapPut("/role-profiles/{id:guid}", UpdateAsync).WithName("UpdateRoleProfile");
        organization.MapGet("/members/{id:guid}/role-profiles", ReadMemberAsync).WithName("GetMemberRoleProfiles");
        organization.MapPut("/members/{id:guid}/role-profiles", SetMemberAsync).WithName("SetMemberRoleProfiles")
            .AllowAfterTrial();
    }

    private static string Collection(HttpContext http, string name) => $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";

    private static async Task<Ok<RoleProfileList>> ListAsync(
        HttpContext http, RoleProfileService profiles, CancellationToken cancellationToken) =>
        TypedResults.Ok(await profiles.ListAsync(http.GetSession(), cancellationToken));

    private static async Task<Created<RoleProfileItem>> CreateAsync(
        NewRoleProfile request, HttpContext http, RoleProfileService profiles, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "role-profiles");
        var created = await profiles.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateRoleProfile", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<RoleProfileItem>> UpdateAsync(
        Guid id, RoleProfileChange change, HttpContext http, RoleProfileService profiles,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await profiles.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateRoleProfile:{id}", change),
            Collection(http, "role-profiles"), cancellationToken));

    private static async Task<Ok<MemberProfiles>> ReadMemberAsync(
        Guid id, HttpContext http, RoleProfileService profiles, CancellationToken cancellationToken) =>
        TypedResults.Ok(await profiles.ReadMemberAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<MemberProfiles>> SetMemberAsync(
        Guid id, MemberProfilesChange change, HttpContext http, RoleProfileService profiles,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await profiles.SetMemberAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"SetMemberRoleProfiles:{id}", change),
            Collection(http, "members"), cancellationToken));
}
