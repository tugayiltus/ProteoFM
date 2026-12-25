using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity.Invitations;

public enum InvitationStatus
{
    Pending,
    Accepted,
    Revoked,

    /// <summary>Follows from the date and is never stored.</summary>
    Expired,
}

/// <summary>Offers a person at one email address the access that the grants describe.</summary>
public sealed class Invitation : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Email { get; init; }

    public required string NormalizedEmail { get; init; }

    public InvitationStatus Status { get; set; } = InvitationStatus.Pending;

    /// <summary>The code itself stands in the message only. Null until the message is written.</summary>
    public byte[]? CodeHash { get; set; }

    /// <summary>The membership that answers for the grants. Sending again changes it.</summary>
    public required Guid InvitedByMembershipId { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>One role that the person gets by accepting.</summary>
public sealed class InvitationGrant : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid InvitationId { get; init; }

    public Guid? FacilityId { get; init; }

    public required Role Role { get; init; }
}
