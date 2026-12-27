using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Trials;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;

namespace ProteoFM.Api.Auth;

internal sealed record DiscoverProvidersRequest(string Organization, string? Email);

internal sealed record DiscoverProvidersResponse(IReadOnlyList<ProviderChoice> Providers);

/// <param name="SampleLogin">A login of the directory, to show what a sign-in would bring. LDAP only.</param>
internal sealed record TestProviderRequest(string? SampleLogin);

internal sealed record SetDomainRequest(bool IsDefault);

internal sealed record EndedSessionsResponse(int Ended);

internal sealed record ApproveLinkRequest(string Email);

/// <summary>Administration of an organization's identity providers and of the identities linked through them.</summary>
internal static class ProviderEndpoints
{
    public static void MapProviders(this IEndpointRouteBuilder routes, IEndpointRouteBuilder organization)
    {
        routes.MapPost("/auth/providers/discover", DiscoverAsync).WithName("DiscoverAuthProviders").AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
        routes.MapGet("/profile/identities", ListOwnAsync).WithName("ListMyIdentities").OpenForVendors();
        routes.MapDelete("/profile/identities/{identityId:guid}", UnlinkOwnAsync).WithName("UnlinkIdentity").OpenForVendors();

        var providers = organization.MapGroup("/auth-providers");
        providers.MapGet("", ListAsync).WithName("ListAuthProviders");
        providers.MapPost("", CreateAsync).WithName("CreateAuthProvider");
        providers.MapGet("/{id:guid}", GetAsync).WithName("GetAuthProvider");
        providers.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateAuthProvider");
        providers.MapPost("/{id:guid}/test", TestAsync).WithName("TestAuthProvider");
        providers.MapPost("/{id:guid}/enable", EnableAsync).WithName("EnableAuthProvider");
        providers.MapPost("/{id:guid}/disable", DisableAsync).WithName("DisableAuthProvider").AllowAfterTrial();
        providers.MapPost("/{id:guid}/end-sessions", EndSessionsAsync).WithName("EndAuthProviderSessions").AllowAfterTrial();
        providers.MapGet("/{id:guid}/events", ListEventsAsync).WithName("ListAuthProviderEvents");
        providers.MapPut("/{id:guid}/domains/{domain}", SetDomainAsync).WithName("SetAuthProviderDomain");
        providers.MapDelete("/{id:guid}/domains/{domain}", RemoveDomainAsync).WithName("RemoveAuthProviderDomain").AllowAfterTrial();
        providers.MapGet("/{id:guid}/identities", ListIdentitiesAsync).WithName("ListAuthProviderIdentities");
        providers.MapDelete("/{id:guid}/identities/{identityId:guid}", RemoveIdentityAsync)
            .WithName("RemoveAuthProviderIdentity").AllowAfterTrial();

        var requests = organization.MapGroup("/link-requests");
        requests.MapGet("", ListRequestsAsync).WithName("ListLinkRequests");
        requests.MapPost("/{id:guid}/approve", ApproveAsync).WithName("ApproveLinkRequest");
        requests.MapPost("/{id:guid}/reject", RejectAsync).WithName("RejectLinkRequest").AllowAfterTrial();
    }

    private static async Task<Ok<DiscoverProvidersResponse>> DiscoverAsync(
        DiscoverProvidersRequest request, ProviderDirectory providers, CancellationToken cancellationToken) =>
        TypedResults.Ok(new DiscoverProvidersResponse(
            await providers.DiscoverAsync(request.Organization, request.Email, cancellationToken)));

    private static async Task<Ok<IReadOnlyList<LinkedIdentity>>> ListOwnAsync(
        HttpContext http, IdentityLinks links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.ListOwnAsync(http.GetSession(), cancellationToken));

    private static async Task<NoContent> UnlinkOwnAsync(
        Guid identityId, HttpContext http, IdentityLinks links, CancellationToken cancellationToken)
    {
        await links.UnlinkOwnAsync(http.GetSession(), identityId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<IReadOnlyList<ProviderView>>> ListAsync(
        HttpContext http, ProviderAdministration providers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await providers.ListAsync(http.GetSession(), cancellationToken));

    private static async Task<Created<ProviderView>> CreateAsync(
        NewProvider request, HttpContext http, ProviderAdministration providers, CancellationToken cancellationToken)
    {
        var created = await providers.CreateAsync(http.GetSession(), request, cancellationToken);
        return TypedResults.Created($"{http.Request.Path}/{created.Id}", created);
    }

    private static async Task<Ok<ProviderView>> GetAsync(
        Guid id, HttpContext http, ProviderAdministration providers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await providers.GetAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<ProviderView>> UpdateAsync(
        Guid id, ProviderChange change, HttpContext http, ProviderAdministration providers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await providers.UpdateAsync(http.GetSession(), id, change, cancellationToken));

    private static async Task<Ok<ProviderTestResult>> TestAsync(
        Guid id, TestProviderRequest? request, HttpContext http, ProviderAdministration providers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await providers.TestAsync(
            http.GetSession(), id,
            new Uri($"{http.Request.Scheme}://{http.Request.Host}{OidcSchemes.CallbackPath(id)}"),
            request?.SampleLogin, cancellationToken));

    private static async Task<NoContent> EnableAsync(
        Guid id, HttpContext http, ProviderAdministration providers, CancellationToken cancellationToken)
    {
        await providers.EnableAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> DisableAsync(
        Guid id, HttpContext http, ProviderAdministration providers, CancellationToken cancellationToken)
    {
        await providers.DisableAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<EndedSessionsResponse>> EndSessionsAsync(
        Guid id, HttpContext http, ProviderAdministration providers, CancellationToken cancellationToken) =>
        TypedResults.Ok(new EndedSessionsResponse(
            await providers.EndSessionsAsync(http.GetSession(), id, cancellationToken)));

    private static async Task<Ok<IReadOnlyList<ProviderEvent>>> ListEventsAsync(
        Guid id, HttpContext http, ProviderAdministration providers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await providers.ListEventsAsync(http.GetSession(), id, cancellationToken));

    private static async Task<NoContent> SetDomainAsync(
        Guid id, string domain, SetDomainRequest request, HttpContext http, ProviderAdministration providers,
        CancellationToken cancellationToken)
    {
        await providers.SetDomainAsync(http.GetSession(), id, domain, request.IsDefault, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RemoveDomainAsync(
        Guid id, string domain, HttpContext http, ProviderAdministration providers,
        CancellationToken cancellationToken)
    {
        await providers.RemoveDomainAsync(http.GetSession(), id, domain, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<IReadOnlyList<MemberIdentity>>> ListIdentitiesAsync(
        Guid id, HttpContext http, IdentityLinks links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.ListAsync(http.GetSession(), id, cancellationToken));

    private static async Task<NoContent> RemoveIdentityAsync(
        Guid id, Guid identityId, HttpContext http, IdentityLinks links, CancellationToken cancellationToken)
    {
        await links.RemoveAsync(http.GetSession(), id, identityId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<IReadOnlyList<LinkRequestView>>> ListRequestsAsync(
        HttpContext http, IdentityLinks links, CancellationToken cancellationToken) =>
        TypedResults.Ok(await links.ListRequestsAsync(http.GetSession(), cancellationToken));

    private static async Task<NoContent> ApproveAsync(
        Guid id, ApproveLinkRequest request, HttpContext http, IdentityLinks links,
        CancellationToken cancellationToken)
    {
        await links.ApproveAsync(http.GetSession(), id, request.Email, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> RejectAsync(
        Guid id, HttpContext http, IdentityLinks links, CancellationToken cancellationToken)
    {
        await links.RejectAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }
}
