using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ProteoFM.Api.Auth;

namespace ProteoFM.Api.Integrations;

/// <summary>
/// Limits what one address sends to the interface for outside systems, also with keys that open nothing. The limit of a
/// single key is in the module.
/// </summary>
internal sealed class IntegrationRateLimit
{
    public const string Section = "Integrations";
    public const string PolicyName = "integration";

    [Range(1, int.MaxValue)]
    public int RequestsPerMinuteFromOneAddress { get; set; } = 600;

    public static RateLimitPartition<string> CreatePartition(HttpContext http) =>
        RateLimitPartition.GetFixedWindowLimiter(SignInRateLimit.GetNetwork(http.Connection.RemoteIpAddress), _ =>
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = http.RequestServices.GetRequiredService<IOptions<IntegrationRateLimit>>().Value
                    .RequestsPerMinuteFromOneAddress,
                Window = TimeSpan.FromMinutes(1),
            });
}
