using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Onboarding;

internal static class OnboardingEndpoints
{
    public static void MapOnboarding(this IEndpointRouteBuilder routes)
    {
        var registration = routes.MapGroup("/registration").AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
        registration.MapGet("", ReadStatus).WithName("GetRegistration");
        registration.MapPost("", RegisterAsync).WithName("Register");
        registration.MapPost("/preview", PreviewAsync).WithName("PreviewRegistration");
        registration.MapPost("/confirm", ConfirmAsync).WithName("ConfirmRegistration");

        // The rule is not a session of an organization: OnboardingAccess finds the person, or refuses.
        var onboarding = routes.MapGroup("/onboarding").AllowAnonymous()
            .RequireRateLimiting(SignInRateLimit.PolicyName);
        onboarding.MapGet("", ReadAsync).WithName("GetOnboarding");
        onboarding.MapPost("/end", EndAsync).WithName("EndOnboarding");
        onboarding.MapPost("/organizations", OpenAsync).WithName("OpenOrganization");
        onboarding.MapPost("/invitations/{id:guid}/accept", AcceptAsync).WithName("AcceptOwnInvitation");
    }

    private static Ok<RegistrationStatus> ReadStatus(RegistrationService registrations) =>
        TypedResults.Ok(registrations.ReadStatus());

    private static async Task<NoContent> RegisterAsync(
        RegistrationRequest input, RegistrationService registrations, CancellationToken cancellationToken)
    {
        await registrations.RequestAsync(input, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<RegistrationPreview>> PreviewAsync(
        RegistrationCode input, HttpContext http, RegistrationService registrations,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(await registrations.PreviewAsync(input.Code, cancellationToken));
    }

    private static async Task<NoContent> ConfirmAsync(
        RegistrationConfirmation input, HttpContext http, RegistrationService registrations, SessionService sessions,
        CancellationToken cancellationToken)
    {
        var confirmed = await registrations.ConfirmAsync(input, cancellationToken);

        // As with a sign-in, the browser belongs to the person who proved the address last.
        if (http.Features.Get<ActiveSession>() is { } previous && previous.UserId != confirmed.UserId)
        {
            await sessions.EndAsync(previous, cancellationToken);
            SessionCookie.Delete(http.Response);
        }

        OnboardingCookie.Write(http.Response, confirmed.Key);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<OnboardingState>> ReadAsync(
        HttpContext http, OnboardingAccess access, OnboardingService onboarding, CancellationToken cancellationToken,
        string? attempt = null)
    {
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(await onboarding.ReadAsync(
            await RequireAsync(http, access, cancellationToken), attempt, cancellationToken));
    }

    private static async Task<NoContent> EndAsync(
        HttpContext http, OnboardingAccess access, CancellationToken cancellationToken)
    {
        await access.EndAsync(OnboardingCookie.Read(http.Request), cancellationToken);
        OnboardingCookie.Delete(http.Response);
        return TypedResults.NoContent();
    }

    private static async Task<Created<OpenedOrganization>> OpenAsync(
        NewOrganization input, HttpContext http, OnboardingAccess access, OnboardingService onboarding,
        CancellationToken cancellationToken)
    {
        var opened = await onboarding.OpenAsync(
            await RequireAsync(http, access, cancellationToken), input,
            WriteKeys.Read(http.Request, "OpenOrganization", input), cancellationToken);
        return TypedResults.Created($"/api/v1/orgs/{opened.Id}", opened);
    }

    private static async Task<Ok<OpenedOrganization>> AcceptAsync(
        Guid id, HttpContext http, OnboardingAccess access, OnboardingService onboarding,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await onboarding.AcceptAsync(
            await RequireAsync(http, access, cancellationToken), id, cancellationToken));

    private static async Task<OnboardingPerson> RequireAsync(
        HttpContext http, OnboardingAccess access, CancellationToken cancellationToken)
    {
        try
        {
            return await access.RequireAsync(
                OnboardingCookie.Read(http.Request), http.Features.Get<ActiveSession>(), cancellationToken);
        }
        catch (RejectedException rejection) when (rejection.Code == OnboardingAccess.OtherPerson)
        {
            // The error handler empties the answer, headers too, so the cookie is cleared after it.
            http.Response.OnStarting(() =>
            {
                OnboardingCookie.Delete(http.Response);
                return Task.CompletedTask;
            });
            throw;
        }
    }
}

/// <summary>Names a person with a confirmed address who has no session yet. It opens nothing but onboarding.</summary>
internal static class OnboardingCookie
{
    private const string Name = "__Host-proteofm-onboarding";

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static void Write(HttpResponse response, string key) => response.Cookies.Append(Name, key, CreateOptions());

    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, CreateOptions());

    private static CookieOptions CreateOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        IsEssential = true,
    };
}
