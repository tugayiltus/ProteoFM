using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Onboarding;

/// <summary>Waits for a person to confirm an email address. Confirming deletes it.</summary>
public sealed class Registration
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    /// <summary>The shortest time between two messages to one address.</summary>
    public static readonly TimeSpan MailInterval = TimeSpan.FromMinutes(5);

    public required Guid Id { get; init; }

    public required string Email { get; init; }

    public required string NormalizedEmail { get; init; }

    public required string Locale { get; init; }

    /// <summary>The code itself stands in the message only. Null until the message is written.</summary>
    public byte[]? CodeHash { get; set; }

    public int MailAttempts { get; set; }

    /// <summary>When the worker tries to send the message. Null after it was sent.</summary>
    public DateTimeOffset? NextMailAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}

/// <summary>
/// Remembers for a short time that a person confirmed the address. It opens an organization or accepts an invitation of
/// this person, and nothing else.
/// </summary>
public sealed class OnboardingSession
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    public required Guid Id { get; init; }

    public required Guid UserId { get; init; }

    public required byte[] KeyHash { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}

/// <summary>
/// Ties one request of a person to the organization that it opened. A repeat finds it here. It stays, because it also
/// tells that a person opened the organization, and when.
/// </summary>
public sealed class OnboardingAttempt : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required string Key { get; init; }

    public required byte[] RequestHash { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
