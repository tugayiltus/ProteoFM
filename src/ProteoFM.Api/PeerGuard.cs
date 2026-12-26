using System.Net;

namespace ProteoFM.Api;

/// <summary>
/// Answers only to the gateway and to this machine, which is where the health check comes from. The API shares other
/// networks too, and what runs there, such as the image service, must not be able to call it. This runs before the
/// forwarded headers are read, so it sees the real address of the connection.
/// </summary>
internal sealed partial class PeerGuard(RequestDelegate next, IConfiguration configuration, ILogger<PeerGuard> logger)
{
    private readonly IPNetwork? gateway =
        configuration["Gateway:Network"] is { } network ? IPNetwork.Parse(network) : null;

    public Task InvokeAsync(HttpContext context)
    {
        if (context.Connection.RemoteIpAddress is { } peer && IsAllowed(peer))
        {
            return next(context);
        }

        LogRefusal(logger);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.Headers.Connection = "close";
        return Task.CompletedTask;
    }

    private bool IsAllowed(IPAddress peer)
    {
        // A socket for both families names an IPv4 address in the IPv6 form.
        var address = peer.IsIPv4MappedToIPv6 ? peer.MapToIPv4() : peer;
        return IPAddress.IsLoopback(address) || gateway?.Contains(address) == true;
    }

    [LoggerMessage(LogLevel.Warning, "A connection that comes neither from the gateway nor from this machine was refused.")]
    private static partial void LogRefusal(ILogger logger);
}
