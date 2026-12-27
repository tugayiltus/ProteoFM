using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;

namespace ProteoFM.Api.Auth;

/// <param name="Login">The login in the directory.</param>
/// <param name="Password">The password in the directory.</param>
/// <param name="Code">The code of the second factor of the ProteoFM account, if it is on.</param>
/// <param name="RecoveryCode">A recovery code instead of the second factor.</param>
internal sealed record DirectorySignInRequest(string Login, string Password, string? Code, string? RecoveryCode);

/// <param name="Password">The local password.</param>
/// <param name="Code">The code of the second factor, if it is on.</param>
/// <param name="RecoveryCode">A recovery code instead of the second factor.</param>
/// <param name="Login">The login in the directory.</param>
/// <param name="DirectoryPassword">The password in the directory.</param>
internal sealed record LinkDirectoryRequest(
    string Password, string? Code, string? RecoveryCode, string Login, string DirectoryPassword);

/// <summary>Sign-in through the LDAP directories of an organization.</summary>
internal static class LdapEndpoints
{
    public static void MapLdap(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/auth/ldap/{providerId:guid}/sign-in", SignInAsync).WithName("SignInLdap").AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
        routes.MapPost("/profile/identities/{providerId:guid}/ldap", LinkAsync).WithName("LinkLdapIdentity").OpenForVendors()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SignInAsync(
        Guid providerId, DirectorySignInRequest request, HttpContext http, DirectorySignIn signIn,
        SessionService sessions, CancellationToken cancellationToken)
    {
        var (key, error) = await signIn.SignInAsync(
            providerId, request.Login, new Credentials(request.Password, request.Code, request.RecoveryCode),
            cancellationToken);
        if (key is null)
        {
            return ApiProblem.Create(StatusOf(error!, StatusCodes.Status401Unauthorized), error!);
        }

        if (http.Features.Get<ActiveSession>() is { } previous)
        {
            await sessions.EndAsync(previous, cancellationToken);
        }

        SessionCookie.Write(http.Response, key);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> LinkAsync(
        Guid providerId, LinkDirectoryRequest request, HttpContext http, DirectorySignIn signIn,
        CancellationToken cancellationToken)
    {
        var error = await signIn.LinkAsync(
            http.GetSession(), providerId, new Credentials(request.Password, request.Code, request.RecoveryCode),
            request.Login, request.DirectoryPassword, cancellationToken);

        // The session is fine, so a wrong directory password must not look like a lost session.
        return error is null
            ? TypedResults.NoContent()
            : ApiProblem.Create(StatusOf(error, StatusCodes.Status400BadRequest), error);
    }

    private static int StatusOf(string error, int notProven) => error switch
    {
        FederatedSignIn.Unavailable => StatusCodes.Status503ServiceUnavailable,
        FederatedSignIn.NotLinked or FederatedSignIn.AccessRevoked => StatusCodes.Status403Forbidden,
        FederatedSignIn.LinkedElsewhere => StatusCodes.Status409Conflict,
        DirectorySignIn.TooManyAttempts => StatusCodes.Status429TooManyRequests,
        _ => notProven,
    };
}
