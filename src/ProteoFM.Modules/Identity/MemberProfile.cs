using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>What an organization sees of its members. Read-only, and without credentials.</summary>
public sealed class MemberProfile : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required string DisplayName { get; init; }

    public string? Email { get; init; }

    /// <summary>Only a confirmed number. It serves to find the copies when the personal data is cleared.</summary>
    public string? PhoneNumber { get; init; }

    public string? NormalizedUserName { get; init; }

    public string? Locale { get; init; }

    public string? TimeZone { get; init; }

    /// <summary>Whether the person has closed the account.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Whether the name is only a neutral one, because the personal data was cleared here.</summary>
    public bool IsCleared { get; init; }

    /// <summary>Whether the account itself was cleared too.</summary>
    public bool IsAccountCleared { get; init; }
}
