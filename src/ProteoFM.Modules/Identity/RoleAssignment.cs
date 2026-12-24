using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>Grants a role for one facility. Only <see cref="Role.OrgAdmin"/> has no facility.</summary>
public sealed class RoleAssignment : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    public Guid? FacilityId { get; init; }

    public required Role Role { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
