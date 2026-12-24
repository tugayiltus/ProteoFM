using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace ProteoFM.Api.Auth;

/// <summary>Limits sign-in attempts from one address. Account lockout limits attempts on one account.</summary>
internal sealed class SignInRateLimit
{
    public const string Section = "SignIn";
    public const string PolicyName = "sign-in";
    private const int DefaultAttempts = 20;
    private const int Ipv6NetworkBytes = 8;

    [Range(1, int.MaxValue)]
    public int AttemptsPerMinute { get; set; } = DefaultAttempts;

    public static RateLimitPartition<string> CreatePartition(HttpContext http) =>
        RateLimitPartition.GetFixedWindowLimiter(GetNetwork(http.Connection.RemoteIpAddress), _ =>
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = http.RequestServices
                    .GetRequiredService<IOptions<SignInRateLimit>>().Value.AttemptsPerMinute,
                Window = TimeSpan.FromMinutes(1),
            });

    // One IPv6 customer usually owns a whole /64, so single addresses would not limit anything.
    private static string GetNetwork(IPAddress? address) => address switch
    {
        null => "unknown",
        { IsIPv4MappedToIPv6: true } => address.MapToIPv4().ToString(),
        { AddressFamily: System.Net.Sockets.AddressFamily.InterNetworkV6 } =>
            Convert.ToHexString(address.GetAddressBytes().AsSpan(0, Ipv6NetworkBytes)),
        _ => address.ToString(),
    };
}
