using Microsoft.AspNetCore.Identity;

namespace ProteoFM.Modules.Identity;

/// <summary>
/// A person. Only local accounts have a user name and a password hash. Federated people have neither,
/// so an equal e-mail address never joins two accounts.
/// </summary>
public sealed class User : IdentityUser<Guid>
{
    public required string DisplayName { get; set; }

    /// <summary>The explicit language choice, or null to follow browser and tenant.</summary>
    public string? Locale { get; set; }

    public string? TimeZone { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the person closed the account. It cannot be opened again.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>Set by the database once the account is closed and no organization needs its data any more.</summary>
    public DateTimeOffset? ClearedAt { get; private set; }

    public int Version { get; set; } = 1;
}
