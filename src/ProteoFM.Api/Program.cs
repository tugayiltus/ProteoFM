using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using ProteoFM.Api;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Profile;
using ProteoFM.Modules;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

builder.Services.AddProteoModules().AddSharedKeys(builder.Configuration).AddFederation();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<OidcSchemes>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ApiProblem.AddDefaultCode);
builder.Services.AddExceptionHandler<RejectionHandler>();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi(ApiContract.DocumentName, ApiContract.Configure);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());

    // Without this, the contract describes every number as "integer or string".
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});

// Only the gateway may name the client's address and protocol. Anybody else could forge them.
var gatewayNetwork = builder.Configuration["Gateway:Network"];
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
    if (gatewayNetwork is not null)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(gatewayNetwork));
    }
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "__Host-proteofm-antiforgery";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.Path = "/";
});
builder.Services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(
        SessionAuthenticationHandler.SchemeName, configureOptions: null);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddOptions<SignInRateLimit>().BindConfiguration(SignInRateLimit.Section)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (rejected, _) =>
    {
        if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
        {
            rejected.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(delay.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    };
    options.AddPolicy(SignInRateLimit.PolicyName, SignInRateLimit.CreatePartition);
});

var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<AntiforgeryMiddleware>();
app.MapHealthChecks("/health/live").AllowAnonymous();
var api = app.MapGroup("/api/v1");
api.MapAuth();
api.MapAccountRecovery();
api.MapProfile();
api.MapAccountSecurity();
api.MapOidc();
api.MapLdap();
api.MapProviders();

await app.RunAsync();
