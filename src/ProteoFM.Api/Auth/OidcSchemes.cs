using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ProteoFM.Modules.Identity.Federation;

namespace ProteoFM.Api.Auth;

/// <summary>
/// Creates the framework's OpenID Connect handler for a provider that is stored in the database. Each revision
/// of each provider is a scheme of its own. The scheme name protects the state, so a callback fits only the
/// provider and the revision that its challenge came from, on every instance.
/// </summary>
internal sealed class OidcSchemes(
    IMemoryCache cache, ProviderSecrets secrets, OidcMetadata metadata, IHttpClientFactory clients,
    IDataProtectionProvider protection, ILoggerFactory loggers)
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(10);

    public static string CallbackPath(Guid providerId) => $"/api/v1/auth/oidc/{providerId}/callback";

    public async Task<OpenIdConnectHandler> CreateHandlerAsync(HttpContext http, FederatedProvider provider)
    {
        var name = NameOf(provider);
        var handler = new OpenIdConnectHandler(
            new FixedOptions(GetOptions(provider)), loggers, HtmlEncoder.Default, UrlEncoder.Default);
        await handler.InitializeAsync(
            new AuthenticationScheme(name, displayName: null, typeof(OpenIdConnectHandler)), http);
        return handler;
    }

    public OpenIdConnectOptions GetOptions(FederatedProvider provider) =>
        cache.GetOrCreate(NameOf(provider), entry =>
        {
            entry.SlidingExpiration = CacheLifetime;
            return CreateOptions(provider);
        })!;

    private static string NameOf(FederatedProvider provider) => $"oidc:{provider.Id}:{provider.Revision}";

    private OpenIdConnectOptions CreateOptions(FederatedProvider provider)
    {
        var settings = provider.Settings.Oidc!;
        var options = new OpenIdConnectOptions
        {
            SignInScheme = SessionAuthenticationHandler.SchemeName,
            ClientId = settings.ClientId,
            ClientSecret = provider.ProtectedSecret is { } secret
                ? secrets.Unprotect(provider.TenantId, provider.Id, secret)
                : null,
            ResponseType = OpenIdConnectResponseType.Code,
            ResponseMode = OpenIdConnectResponseMode.Query,
            UsePkce = true,
            SaveTokens = false,
            MapInboundClaims = false,
            DisableTelemetry = true,
            CallbackPath = CallbackPath(provider.Id),
            RemoteAuthenticationTimeout = SignInTimeout,
            Backchannel = clients.CreateClient(ApprovedDestinations.HttpClientName),
            ConfigurationManager = metadata.CreateManager(settings),
            Events = new OpenIdConnectEvents
            {
                OnTicketReceived = context => OidcEndpoints.CompleteAsync(context, provider),
                OnRemoteFailure = OidcEndpoints.FailAsync,
            },
        };
        options.Scope.Add("email");
        options.TokenValidationParameters.ValidIssuer = settings.Issuer;
        foreach (var cookie in new[] { options.CorrelationCookie, options.NonceCookie })
        {
            // The answer is a top-level navigation, so the cookies need not follow requests from other sites.
            cookie.SameSite = SameSiteMode.Lax;
            cookie.SecurePolicy = CookieSecurePolicy.Always;
        }

        new OpenIdConnectPostConfigureOptions(protection).PostConfigure(NameOf(provider), options);
        return options;
    }

    private sealed class FixedOptions(OpenIdConnectOptions options) : IOptionsMonitor<OpenIdConnectOptions>
    {
        public OpenIdConnectOptions CurrentValue => options;

        public OpenIdConnectOptions Get(string? name) => options;

        public IDisposable? OnChange(Action<OpenIdConnectOptions, string?> listener) => null;
    }
}
