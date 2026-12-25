using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Organizations;

internal static class TeamEndpoints
{
    public static void MapTeams(this IEndpointRouteBuilder organization)
    {
        var teams = organization.MapGroup("/teams");
        teams.MapGet("", ListAsync).WithName("ListTeams");
        teams.MapPost("", CreateAsync).WithName("CreateTeam");
        teams.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateTeam");
        teams.MapPut("/{id:guid}/members", SetMembersAsync).WithName("SetTeamMembers");
        teams.MapPut("/{id:guid}/leader", SetLeaderAsync).WithName("SetTeamLeader");
        teams.MapPost("/{id:guid}/deactivate", DeactivateAsync).WithName("DeactivateTeam");
        teams.MapPost("/{id:guid}/activate", ActivateAsync).WithName("ActivateTeam");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/teams";

    private static async Task<Ok<Page<TeamItem>>> ListAsync(
        HttpContext http, TeamService teams, CancellationToken cancellationToken, string? search = null,
        Guid? facilityId = null, bool? active = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await teams.ListAsync(
            http.GetSession(), new TeamFilter(search, facilityId, active), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Created<TeamItem>> CreateAsync(
        NewTeam request, HttpContext http, TeamService teams, CancellationToken cancellationToken)
    {
        var created = await teams.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateTeam", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<TeamItem>> UpdateAsync(
        Guid id, TeamChange change, HttpContext http, TeamService teams, CancellationToken cancellationToken) =>
        TypedResults.Ok(await teams.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateTeam:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<TeamItem>> SetMembersAsync(
        Guid id, MemberSelection selection, HttpContext http, TeamService teams,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await teams.SetMembersAsync(
            http.GetSession(), id, selection, WriteKeys.Read(http.Request, $"SetTeamMembers:{id}", selection),
            Collection(http), cancellationToken));

    private static async Task<Ok<TeamItem>> SetLeaderAsync(
        Guid id, LeaderChange change, HttpContext http, TeamService teams, CancellationToken cancellationToken) =>
        TypedResults.Ok(await teams.SetLeaderAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"SetTeamLeader:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<Ok<TeamItem>> DeactivateAsync(
        Guid id, VersionBody body, HttpContext http, TeamService teams, CancellationToken cancellationToken) =>
        TypedResults.Ok(await teams.SetActiveAsync(
            http.GetSession(), id, isActive: false, body.Version,
            WriteKeys.Read(http.Request, $"DeactivateTeam:{id}", body), Collection(http), cancellationToken));

    private static async Task<Ok<TeamItem>> ActivateAsync(
        Guid id, VersionBody body, HttpContext http, TeamService teams, CancellationToken cancellationToken) =>
        TypedResults.Ok(await teams.SetActiveAsync(
            http.GetSession(), id, isActive: true, body.Version,
            WriteKeys.Read(http.Request, $"ActivateTeam:{id}", body), Collection(http), cancellationToken));
}
