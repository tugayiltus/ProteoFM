using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ProteoFM.Api.Auth;

namespace ProteoFM.Api.WorkOrders;

/// <summary>
/// Limits what one address sends without an account. The numbers leave room for a building whose visitors share one
/// address. The limits of a link and of an organization are in the module.
/// </summary>
internal sealed class GuestRateLimit
{
    public const string Section = "Guests";
    public const string Read = "guest-read";
    public const string Send = "guest-send";
    public const string Photo = "guest-photo";

    [Range(1, int.MaxValue)]
    public int ReadsPerMinute { get; set; } = 30;

    [Range(1, int.MaxValue)]
    public int RequestsPerHour { get; set; } = 20;

    [Range(1, int.MaxValue)]
    public int PhotosPerHour { get; set; } = 60;

    public static RateLimitPartition<string> LimitReads(HttpContext http) =>
        Limit(http, limit => limit.ReadsPerMinute, TimeSpan.FromMinutes(1));

    public static RateLimitPartition<string> LimitRequests(HttpContext http) =>
        Limit(http, limit => limit.RequestsPerHour, TimeSpan.FromHours(1));

    public static RateLimitPartition<string> LimitPhotos(HttpContext http) =>
        Limit(http, limit => limit.PhotosPerHour, TimeSpan.FromHours(1));

    private static RateLimitPartition<string> Limit(
        HttpContext http, Func<GuestRateLimit, int> read, TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(SignInRateLimit.GetNetwork(http.Connection.RemoteIpAddress), _ =>
            new FixedWindowRateLimiterOptions
            {
                PermitLimit = read(http.RequestServices.GetRequiredService<IOptions<GuestRateLimit>>().Value),
                Window = window,
            });
}
