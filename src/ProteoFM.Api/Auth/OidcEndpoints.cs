using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using ProteoFM.Api.Vendors;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;

namespace ProteoFM.Api.Auth;

/// <param name="LogoutUrl">Where the browser can end the session at the provider, if the provider supports it.</param>
internal sealed record UpstreamLogoutResponse(string? LogoutUrl);

internal sealed record LinkRedirectResponse(string RedirectUrl);

/// <summary>Sign-in through OpenID Connect providers. The browser comes here directly, never through the web app.</summary>
internal static partial class OidcEndpoints
{
    private const string LogoutEvent = "http://schemas.openid.net/event/backchannel-logout";
    private const string LinkSessionKey = "proteofm.link";
    private const string ConfirmSessionKey = "proteofm.confirm";
    private const string SecurityPage = "/profile/security";
    private const string PersonalDataPage = "/profile/data";
    private const string SignInPage = "/sign-in";
    private static readonly TimeSpan LogoutTokenAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(1);

    public static void MapOidc(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/auth/oidc/{providerId:guid}");
        group.MapGet("/challenge", ChallengeAsync).WithName("StartOidcSignIn").AllowAnonymous();
        group.MapGet("/callback", FinishAsync).WithName("FinishOidcSignIn").AllowAnonymous();
        group.MapPost("/logout", LogOutAsync).WithName("SignOutOidc").OpenForVendors();

        // The provider's server calls this. It has no cookies, and its signature proves who it is.
        group.MapPost("/backchannel-logout", LogOutFromProviderAsync).WithName("EndOidcSessions")
            .AllowAnonymous().DisableAntiforgery();
        routes.MapPost("/profile/identities/{providerId:guid}", StartLinkAsync).WithName("LinkIdentity").OpenForVendors();
        routes.MapPost("/profile/reauthenticate", StartConfirmationAsync).WithName("StartReauthentication").OpenForVendors();
    }

    /// <summary>Uses the identity that the handler has validated instead of the handler's own sign-in.</summary>
    public static async Task CompleteAsync(TicketReceivedContext context, FederatedProvider provider)
    {
        context.HandleResponse();
        var http = context.HttpContext;
        var principal = context.Principal!;
        var identity = new ProvenIdentity(
            principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? string.Empty,
            principal.FindFirstValue(JwtRegisteredClaimNames.Email),
            principal.FindFirstValue(JwtRegisteredClaimNames.Name),
            principal.FindFirstValue(JwtRegisteredClaimNames.Sid),
            ReadTime(principal.FindFirstValue(JwtRegisteredClaimNames.AuthTime)));
        var signIn = http.RequestServices.GetRequiredService<FederatedSignIn>();
        var active = http.Features.Get<ActiveSession>();
        if (context.Properties!.Items.TryGetValue(LinkSessionKey, out var sessionId))
        {
            // The link belongs to the session that asked for it, not to whoever is signed in by now.
            var problem = active is not null && active.Id.ToString() == sessionId
                ? await signIn.LinkAsync(active, provider, identity, http.RequestAborted)
                : FederatedSignIn.Failed;
            http.Response.Redirect(problem is null ? SecurityPage : $"{SecurityPage}?error={problem}");
            return;
        }

        if (context.Properties.Items.TryGetValue(ConfirmSessionKey, out var confirmed))
        {
            var problem = active is not null && active.Id.ToString() == confirmed
                ? await signIn.ConfirmAsync(active, provider, identity, http.RequestAborted)
                : FederatedSignIn.Failed;
            http.Response.Redirect(problem is null ? PersonalDataPage : $"{PersonalDataPage}?error={problem}");
            return;
        }

        var (key, error) = await signIn.SignInAsync(
            provider, identity, secondFactor: null, http.RequestAborted);
        if (key is null)
        {
            http.Response.Redirect(SignInWith(error!));
            return;
        }

        if (active is not null)
        {
            await http.RequestServices.GetRequiredService<SessionService>().EndAsync(active, http.RequestAborted);
        }

        SessionCookie.Write(http.Response, key);
        http.Response.Redirect(ToLocalPath(context.ReturnUri));
    }

    /// <summary>The handler has already logged the reason. The browser learns only that it failed.</summary>
    public static Task FailAsync(RemoteFailureContext context)
    {
        context.HandleResponse();
        context.Response.Redirect(context.Properties?.Items.ContainsKey(ConfirmSessionKey) == true
            ? $"{PersonalDataPage}?error={FederatedSignIn.Failed}"
            : SignInWith(FederatedSignIn.Failed));
        return Task.CompletedTask;
    }

    /// <returns>The time in the token, or null when there is none that can be read.</returns>
    private static DateTimeOffset? ReadTime(string? seconds) =>
        long.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        && value <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            ? DateTimeOffset.FromUnixTimeSeconds(value)
            : null;

    private static string SignInWith(string code) => $"{SignInPage}?error={code}";

    /// <summary>Keeps redirects on this site. Browsers read a backslash like a slash.</summary>
    private static string ToLocalPath(string? address) =>
        address is ['/', ..] and not ['/', '/' or '\\', ..] && !address.Any(char.IsControl) ? address : "/";

    private static async Task<IResult> ChallengeAsync(
        Guid providerId, string? returnUrl, HttpContext http, ProviderDirectory providers, OidcSchemes schemes,
        ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        if (await FindEnabledAsync(providerId, providers, cancellationToken) is not { } provider
            || await ReadMetadataAsync(provider, schemes, loggers, cancellationToken) is null)
        {
            return TypedResults.LocalRedirect(SignInWith(FederatedSignIn.Unavailable));
        }

        var handler = await schemes.CreateHandlerAsync(http, provider);
        await handler.ChallengeAsync(new AuthenticationProperties { RedirectUri = ToLocalPath(returnUrl) });
        return TypedResults.Empty;
    }

    private static async Task<IResult> FinishAsync(
        Guid providerId, HttpContext http, ProviderDirectory providers, OidcSchemes schemes,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await FindEnabledAsync(providerId, providers, cancellationToken) is not { } provider)
        {
            return TypedResults.LocalRedirect(SignInWith(FederatedSignIn.Unavailable));
        }

        var handler = await schemes.CreateHandlerAsync(http, provider);
        return await handler.HandleRequestAsync()
            ? TypedResults.Empty
            : TypedResults.LocalRedirect(SignInWith(FederatedSignIn.Failed));
    }

    private static async Task<Results<Ok<LinkRedirectResponse>, ProblemHttpResult>> StartLinkAsync(
        Guid providerId, Credentials credentials, HttpContext http, AccountSecurityService security,
        ProviderDirectory providers, OidcSchemes schemes, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var active = http.GetSession();
        if (await FindEnabledAsync(providerId, providers, cancellationToken) is not { } provider
            || provider.TenantId != active.TenantId)
        {
            return ApiProblem.Create(StatusCodes.Status404NotFound, "not_found");
        }

        await security.VerifyAsync(active, credentials, cancellationToken);
        if (await ReadMetadataAsync(provider, schemes, loggers, cancellationToken) is null)
        {
            return ApiProblem.Create(StatusCodes.Status503ServiceUnavailable, FederatedSignIn.Unavailable);
        }

        return TypedResults.Ok(await ReadChallengeAsync(http, schemes, provider, new AuthenticationProperties
        {
            RedirectUri = SecurityPage,
            Items = { [LinkSessionKey] = active.Id.ToString() },
        }));
    }

    /// <summary>
    /// Sends the person to the provider of the session, which has to ask again. A live session there is not enough,
    /// and the time in the answer shows whether the provider did ask.
    /// </summary>
    private static async Task<Results<Ok<LinkRedirectResponse>, ProblemHttpResult>> StartConfirmationAsync(
        HttpContext http, ProviderDirectory providers, OidcSchemes schemes, ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var active = http.GetSession();
        if (active.ProviderId is not { } providerId
            || await FindEnabledAsync(providerId, providers, cancellationToken) is not { } provider)
        {
            return ApiProblem.Create(StatusCodes.Status404NotFound, "not_found");
        }

        if (await ReadMetadataAsync(provider, schemes, loggers, cancellationToken) is null)
        {
            return ApiProblem.Create(StatusCodes.Status503ServiceUnavailable, FederatedSignIn.Unavailable);
        }

        return TypedResults.Ok(await ReadChallengeAsync(http, schemes, provider, new OpenIdConnectChallengeProperties
        {
            RedirectUri = PersonalDataPage,
            Prompt = OpenIdConnectPrompt.Login,
            MaxAge = TimeSpan.Zero,
            Items = { [ConfirmSessionKey] = active.Id.ToString() },
        }));
    }

    private static async Task<LinkRedirectResponse> ReadChallengeAsync(
        HttpContext http, OidcSchemes schemes, FederatedProvider provider, AuthenticationProperties properties)
    {
        var handler = await schemes.CreateHandlerAsync(http, provider);
        await handler.ChallengeAsync(properties);

        // A script sent this request, so it gets the address instead of a redirect.
        var target = http.Response.Headers.Location.ToString();
        http.Response.Headers.Remove("Location");
        http.Response.StatusCode = StatusCodes.Status200OK;
        return new LinkRedirectResponse(target);
    }

    /// <summary>
    /// Ends the local session first, so signing out works even when the provider does not answer. No token is
    /// stored, so the provider may ask the person to confirm.
    /// </summary>
    private static async Task<Results<Ok<UpstreamLogoutResponse>, ProblemHttpResult>> LogOutAsync(
        Guid providerId, HttpContext http, SessionService sessions, ProviderDirectory providers, OidcSchemes schemes,
        ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var active = http.GetSession();
        if (active.ProviderId != providerId)
        {
            return ApiProblem.Create(StatusCodes.Status404NotFound, "not_found");
        }

        await sessions.EndAsync(active, cancellationToken);
        SessionCookie.Delete(http.Response);
        var provider = await providers.FindAsync(providerId, cancellationToken);
        var endpoint = provider is { Kind: AuthProviderKind.Oidc }
            ? (await ReadMetadataAsync(provider, schemes, loggers, cancellationToken))?.EndSessionEndpoint
            : null;
        return TypedResults.Ok(new UpstreamLogoutResponse(string.IsNullOrEmpty(endpoint)
            ? null
            : QueryHelpers.AddQueryString(endpoint, new Dictionary<string, string?>
            {
                ["client_id"] = provider!.Settings.Oidc!.ClientId,
                ["post_logout_redirect_uri"] = $"{http.Request.Scheme}://{http.Request.Host}{SignInPage}",
            })));
    }

    private static async Task<Results<Ok, ProblemHttpResult>> LogOutFromProviderAsync(
        Guid providerId, [FromForm(Name = "logout_token")] string? token, HttpContext http,
        ProviderDirectory providers, OidcSchemes schemes, FederatedSignIn signIn, TimeProvider clock,
        ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await providers.FindAsync(providerId, cancellationToken) is not { Kind: AuthProviderKind.Oidc } provider
            || string.IsNullOrEmpty(token))
        {
            return Refuse();
        }

        if (await ReadMetadataAsync(provider, schemes, loggers, cancellationToken) is null)
        {
            return ApiProblem.Create(StatusCodes.Status503ServiceUnavailable, FederatedSignIn.Unavailable);
        }

        var settings = provider.Settings.Oidc!;
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.ClientId,
            ConfigurationManager = (BaseConfigurationManager)schemes.GetOptions(provider).ConfigurationManager!,

            // Older providers send no expiry. The issue time below limits the age in any case.
            RequireExpirationTime = false,
        });
        if (!result.IsValid || result.SecurityToken is not JsonWebToken logout || !IsLogout(logout, clock.GetUtcNow()))
        {
            return Refuse();
        }

        logout.TryGetPayloadValue<string>(JwtRegisteredClaimNames.Sid, out var sessionId);
        await signIn.EndSessionsAsync(
            provider, logout.Subject, sessionId, new DateTimeOffset(logout.IssuedAt) + ClockTolerance,
            cancellationToken);
        return TypedResults.Ok();

        static ProblemHttpResult Refuse() =>
            ApiProblem.Create(StatusCodes.Status400BadRequest, "auth.logout_token_invalid");
    }

    /// <summary>An identity token has the same signature. Only a logout token names the event and has no nonce.</summary>
    private static bool IsLogout(JsonWebToken token, DateTimeOffset now)
    {
        var age = now - new DateTimeOffset(token.IssuedAt);
        return age < LogoutTokenAge && age > -ClockTolerance
            && !token.TryGetPayloadValue<object>(JwtRegisteredClaimNames.Nonce, out _)
            && token.TryGetPayloadValue<JsonElement>("events", out var events)
            && events.ValueKind == JsonValueKind.Object && events.TryGetProperty(LogoutEvent, out _)
            && (!string.IsNullOrEmpty(token.Subject)
                || token.TryGetPayloadValue<string>(JwtRegisteredClaimNames.Sid, out _));
    }

    private static async Task<FederatedProvider?> FindEnabledAsync(
        Guid providerId, ProviderDirectory providers, CancellationToken cancellationToken) =>
        await providers.FindAsync(providerId, cancellationToken) is
        { IsEnabled: true, Kind: AuthProviderKind.Oidc } provider
            ? provider
            : null;

    /// <returns>The metadata, or null when the provider does not answer or its metadata is not acceptable.</returns>
    private static async Task<OpenIdConnectConfiguration?> ReadMetadataAsync(
        FederatedProvider provider, OidcSchemes schemes, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        try
        {
            return await schemes.GetOptions(provider).ConfigurationManager!.GetConfigurationAsync(cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            LogUnavailable(
                loggers.CreateLogger(typeof(OidcEndpoints)), provider.Id, exception.GetBaseException().GetType().Name);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Identity provider {ProviderId} is not available: {Cause}.")]
    private static partial void LogUnavailable(ILogger logger, Guid providerId, string cause);
}
