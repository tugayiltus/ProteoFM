using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>Links a person to one organization. Access ends when it is no longer active.</summary>
public sealed class Membership : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public bool IsActive { get; set; } = true;

    /// <summary>A local administrator who can sign in when every external provider is down.</summary>
    public bool IsEmergencyAdmin { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the organization cleared what it holds about the person. It then sees a neutral name.</summary>
    public DateTimeOffset? PersonalDataClearedAt { get; set; }

    public int Version { get; set; } = 1;
}
