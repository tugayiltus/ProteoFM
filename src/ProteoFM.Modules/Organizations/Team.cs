using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Organizations;

/// <summary>People who work together in one site. Neither the team nor its lead gives a permission.</summary>
public sealed class Team : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>Always one of the members of the team.</summary>
    public Guid? LeaderMembershipId { get; set; }

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

public sealed class TeamMember : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid TeamId { get; init; }

    public required Guid MembershipId { get; init; }
}
