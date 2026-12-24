using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>A server-side sign-in ticket. The browser holds only the random key, stored here as a hash.</summary>
public sealed class UserSession : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public Guid? ProviderId { get; init; }

    public required byte[] KeyHash { get; init; }

    public required byte[] Ticket { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset LastSeenAt { get; set; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
