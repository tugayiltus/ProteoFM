using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Auth;

internal sealed record AntiforgeryResponse(string Token);

internal sealed record LocalSignInRequest(
    string Organization, string Email, string Password, string? Code, string? RecoveryCode);

internal sealed record SwitchOrganizationRequest(Guid OrganizationId);

internal static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/antiforgery", GetAntiforgeryToken).WithName("GetAntiforgeryToken").AllowAnonymous();
        routes.MapGet("/me", GetMeAsync).WithName("GetMe").OpenForVendors();
        routes.MapPost("/auth/local/sign-in", SignInAsync).WithName("SignInLocal").AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
        routes.MapPost("/auth/sign-out", SignOutAsync).WithName("SignOut").OpenForVendors();
        routes.MapPost("/auth/organization", SwitchOrganizationAsync).WithName("SwitchOrganization").OpenForVendors();
    }

    private static Ok<AntiforgeryResponse> GetAntiforgeryToken(HttpContext http, IAntiforgery antiforgery)
    {
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new AntiforgeryResponse(antiforgery.GetAndStoreTokens(http).RequestToken!));
    }

    private static async Task<Ok<Account>> GetMeAsync(
        HttpContext http, AccountReader accounts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await accounts.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Results<NoContent, ProblemHttpResult>> SignInAsync(
        LocalSignInRequest request, HttpContext http, LocalSignInService signIn, SessionService sessions,
        CancellationToken cancellationToken)
    {
        var (result, key) = await signIn.SignInAsync(
            request.Organization, request.Email,
            new Credentials(request.Password, request.Code, request.RecoveryCode), cancellationToken);
        if (result != CredentialResult.Valid)
        {
            return ApiProblem.Create(StatusCodes.Status401Unauthorized, result switch
            {
                CredentialResult.MfaRequired => "auth.mfa_required",
                CredentialResult.MfaInvalid => "auth.mfa_invalid",
                _ => "auth.invalid_credentials",
            });
        }

        if (http.Features.Get<ActiveSession>() is { } previous)
        {
            await sessions.EndAsync(previous, cancellationToken);
        }

        SessionCookie.Write(http.Response, key!);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> SignOutAsync(
        HttpContext http, SessionService sessions, CancellationToken cancellationToken)
    {
        await sessions.EndAsync(http.GetSession(), cancellationToken);
        SessionCookie.Delete(http.Response);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SwitchOrganizationAsync(
        SwitchOrganizationRequest request, HttpContext http, SessionService sessions,
        CancellationToken cancellationToken)
    {
        var (outcome, key) = await sessions.SwitchAsync(
            http.GetSession(), request.OrganizationId, cancellationToken);
        switch (outcome)
        {
            case SwitchOutcome.NotAMember:
                return ApiProblem.Create(StatusCodes.Status404NotFound, "organization.not_found");
            case SwitchOutcome.ReauthenticationRequired:
                return ApiProblem.Create(StatusCodes.Status403Forbidden, "auth.reauthentication_required");
            case SwitchOutcome.SessionEnded:
                return ApiProblem.Create(StatusCodes.Status401Unauthorized, "auth.required");
            default:
                SessionCookie.Write(http.Response, key!);
                return TypedResults.NoContent();
        }
    }

    public static ActiveSession GetSession(this HttpContext http) => http.Features.GetRequiredFeature<ActiveSession>();
}
