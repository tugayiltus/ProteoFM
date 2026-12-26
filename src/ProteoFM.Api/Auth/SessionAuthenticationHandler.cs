using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using ProteoFM.Api.Onboarding;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Api.Auth;

/// <summary>
/// Authenticates the session cookie against PostgreSQL on every request. The framework's cookie handler
/// keeps the old key when a signed-in browser signs in again; here every sign-in gets a new key.
/// </summary>
internal sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    SessionService sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Session";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (SessionCookie.Read(Request) is not { } key)
        {
            return AuthenticateResult.NoResult();
        }

        if (await sessions.FindAsync(key, BrowserLanguage.Read(Request), Context.RequestAborted) is not { } active)
        {
            return AuthenticateResult.Fail("The session is unknown, expired or revoked.");
        }

        Context.Features.Set(active);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, active.UserId.ToString())], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}

/// <summary>
/// The cookie that names a session. The prefix makes browsers refuse a copy from a sibling domain. Each change of the
/// session also clears the key of a registration, which can belong to somebody else who used this browser.
/// </summary>
internal static class SessionCookie
{
    private const string Name = "__Host-proteofm-session";

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static void Write(HttpResponse response, string key)
    {
        response.Cookies.Append(Name, key, CreateOptions());
        OnboardingCookie.Delete(response);
    }

    public static void Delete(HttpResponse response)
    {
        response.Cookies.Delete(Name, CreateOptions());
        OnboardingCookie.Delete(response);
    }

    private static CookieOptions CreateOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        IsEssential = true,
    };
}
