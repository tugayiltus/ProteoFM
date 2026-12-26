using Microsoft.Extensions.Options;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>Where the deployment operator lets identity traffic go.</summary>
public sealed class FederationOptions
{
    public const string Section = "Federation";

    /// <summary>Entries such as <c>login.example.com</c> or <c>ldap.example.com:636</c>. An empty list allows nothing.</summary>
    public IReadOnlyList<string> ApprovedHosts { get; init; } = [];

    /// <summary>
    /// A folder with the certificate authorities of the LDAP servers, prepared with <c>openssl rehash</c>. Null
    /// uses the authorities that the system trusts.
    /// </summary>
    public string? TrustedCertificatesPath { get; init; }
}

/// <summary>
/// Organization administrators type the addresses of their providers. Without this list they could make the
/// server call anything inside its own network.
/// </summary>
public sealed class ApprovedDestinations(
    IOptions<FederationOptions> options, IOptions<OutboundOptions> outbound)
{
    /// <summary>The HTTP client for all requests to identity providers.</summary>
    public const string HttpClientName = "identity-providers";

    private const int HttpsPort = 443;
    private readonly HashSet<string> hosts = options.Value.ApprovedHosts
        .Select(entry => entry.Contains(':', StringComparison.Ordinal) ? entry : $"{entry}:{HttpsPort}")
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool Allows(string host, int port) => !outbound.Value.Paused && hosts.Contains($"{host}:{port}");

    public bool Allows(Uri? address) => IsWebAddress(address) && Allows(address!.IdnHost, address.Port);

    /// <summary>Whether a browser may be sent there.</summary>
    public static bool IsWebAddress(Uri? address) =>
        address is { IsAbsoluteUri: true, UserInfo: "" } && address.Scheme == Uri.UriSchemeHttps;
}

public sealed class DestinationNotApprovedException()
    : HttpRequestException("The destination is not in Federation:ApprovedHosts.");

/// <summary>Checks every request, because a provider's metadata names further addresses.</summary>
internal sealed class ApprovedDestinationHandler(ApprovedDestinations destinations) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) =>
        destinations.Allows(request.RequestUri)
            ? base.SendAsync(request, cancellationToken)
            : throw new DestinationNotApprovedException();
}
