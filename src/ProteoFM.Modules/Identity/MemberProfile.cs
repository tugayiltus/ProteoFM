using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>What an organization sees of its members. Read-only, and without credentials.</summary>
public sealed class MemberProfile : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required string DisplayName { get; init; }

    public string? Email { get; init; }

    public string? NormalizedUserName { get; init; }

    public string? Locale { get; init; }

    public string? TimeZone { get; init; }
}
