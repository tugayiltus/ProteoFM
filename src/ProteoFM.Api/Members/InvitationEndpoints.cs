using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Members;

/// <param name="OrganizationId">The organization that the person belongs to now.</param>
internal sealed record JoinedOrganization(Guid OrganizationId);

internal static class InvitationEndpoints
{
    public static void MapInvitations(this IEndpointRouteBuilder organization)
    {
        var invitations = organization.MapGroup("/invitations");
        invitations.MapGet("", ListAsync).WithName("ListInvitations");
        invitations.MapGet("/options", ReadOptionsAsync).WithName("GetInvitationOptions");
        invitations.MapPost("", CreateAsync).WithName("CreateInvitation");
        invitations.MapPost("/{id:guid}/revoke", RevokeAsync).WithName("RevokeInvitation").AllowAfterTrial();
        invitations.MapPost("/{id:guid}/resend", ResendAsync).WithName("ResendInvitation");
    }

    public static void MapInvitationAcceptance(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/invitations/accept", AcceptAsync).WithName("AcceptInvitation").AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
        routes.MapPost("/invitations/address", GiveAddressAsync).WithName("GiveInvitationAddress").AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/invitations";

    private static async Task<Ok<Page<InvitationItem>>> ListAsync(
        HttpContext http, InvitationService invitations, CancellationToken cancellationToken, string? search = null,
        InvitationStatus? status = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await invitations.ListAsync(
            http.GetSession(), new InvitationFilter(search, status), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<InvitationOptions>> ReadOptionsAsync(
        HttpContext http, InvitationService invitations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await invitations.ReadOptionsAsync(http.GetSession(), cancellationToken));

    private static async Task<NoContent> GiveAddressAsync(
        InvitationReceiver input, InvitationAddress address, CancellationToken cancellationToken)
    {
        await address.GiveAsync(input, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Created<InvitationItem>> CreateAsync(
        NewInvitation input, HttpContext http, InvitationService invitations, CancellationToken cancellationToken)
    {
        var created = await invitations.CreateAsync(
            http.GetSession(), input, WriteKeys.Read(http.Request, "CreateInvitation", input), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<InvitationItem>> RevokeAsync(
        Guid id, VersionBody body, HttpContext http, InvitationService invitations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await invitations.RevokeAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"RevokeInvitation:{id}", body),
            Collection(http), cancellationToken));

    private static async Task<Ok<InvitationItem>> ResendAsync(
        Guid id, VersionBody body, HttpContext http, InvitationService invitations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await invitations.ResendAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"ResendInvitation:{id}", body),
            Collection(http), cancellationToken));

    private static async Task<Ok<JoinedOrganization>> AcceptAsync(
        InvitationAnswer answer, HttpContext http, InvitationAcceptance acceptance,
        CancellationToken cancellationToken)
    {
        var accepted = await acceptance.AcceptAsync(answer, http.Features.Get<ActiveSession>(), cancellationToken);
        if (accepted.SessionKey is { } key)
        {
            SessionCookie.Write(http.Response, key);
        }

        return TypedResults.Ok(new JoinedOrganization(accepted.OrganizationId));
    }
}
