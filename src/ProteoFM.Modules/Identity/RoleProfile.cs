using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>An own role of an organization: a name for some of the permissions (ADR-0065).</summary>
public sealed class RoleProfile : ITenantOwned
{
    /// <summary>
    /// What stays with the administrator. The first ends the access of people, also of administrators, the second decides
    /// who can sign in and what the rules of the organization do, and the third gives keys to outside systems.
    /// </summary>
    internal static readonly IReadOnlySet<Permission> Kept =
        new HashSet<Permission>
        {
            Permission.ManageMembers, Permission.ManageOrgSettings, Permission.ManageIntegrations,
        };

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    /// <summary>The names of the permissions.</summary>
    public required List<string> Permissions { get; set; }

    /// <summary>One out of use gives nothing, also to those who have it.</summary>
    public bool IsActive { get; set; } = true;

    public int Version { get; set; } = 1;

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>A stored name that this version of the program does not know gives nothing.</summary>
    internal static IReadOnlySet<Permission> Read(IEnumerable<string> names) =>
        Enum.GetValues<Permission>().Where(permission => !Kept.Contains(permission)
            && names.Contains(permission.ToString(), StringComparer.Ordinal)).ToHashSet();
}

/// <summary>Gives an own role to a member, at one facility or in the whole organization without a facility.</summary>
public sealed class RoleProfileGrant : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    public required Guid ProfileId { get; init; }

    public Guid? FacilityId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
