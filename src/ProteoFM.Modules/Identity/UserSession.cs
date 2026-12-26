using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>A server-side session. The browser holds only the random key, stored here as a hash.</summary>
public sealed class UserSession : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public Guid? ProviderId { get; init; }

    /// <summary>The name of the session at the identity provider. The provider uses it to end this one.</summary>
    public string? UpstreamSessionId { get; init; }

    public required byte[] KeyHash { get; init; }

    /// <summary>
    /// When the identity provider last asked the person to prove who they are. The start of the session does not say
    /// that: a provider can open a new one without a question. Empty when the provider did not tell.
    /// </summary>
    public DateTimeOffset? AuthenticatedAt { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset LastSeenAt { get; set; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
