using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity.Joining;

public enum JoinRequestStatus
{
    Pending,
    Approved,
    Rejected,

    /// <summary>The person has closed the account before an administrator decided.</summary>
    Withdrawn,
}

/// <summary>Lets people who hold the link ask for one role at one site. The link itself gives no access.</summary>
public sealed class JoinLink : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Role Role { get; init; }

    /// <summary>The code itself is shown once, when the link is created.</summary>
    public required byte[] CodeHash { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required int MaxUses { get; init; }

    /// <summary>Counts the requests that were filed, whatever became of them.</summary>
    public int Uses { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>Waits for a guest to prove an email address. Filing the request deletes it.</summary>
public sealed class JoinProof : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    /// <summary>The shortest time between two messages to one address.</summary>
    public static readonly TimeSpan MailInterval = TimeSpan.FromMinutes(5);

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid JoinLinkId { get; init; }

    public required string Email { get; init; }

    public required string NormalizedEmail { get; init; }

    /// <summary>The code itself stands in the message only. Null until the message is written.</summary>
    public byte[]? CodeHash { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}

/// <summary>A person asks for the role and the site of a link. An administrator decides.</summary>
public sealed class JoinRequest : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid JoinLinkId { get; init; }

    public required Guid UserId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Role Role { get; init; }

    /// <summary>A copy, because an organization cannot read the account of a person who is not a member.</summary>
    public required string Email { get; set; }

    public required string DisplayName { get; set; }

    /// <summary>A number that a guest confirmed with a code before asking, or null.</summary>
    public string? Phone { get; set; }

    /// <summary>False after the person has closed the account or the organization has cleared the personal data.</summary>
    internal bool HasAddress => Email.Contains('@');

    public JoinRequestStatus Status { get; set; } = JoinRequestStatus.Pending;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
