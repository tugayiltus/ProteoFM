namespace ProteoFM.Modules.Identity;

public enum Permission
{
    ManageMembers,
    ManageOrgSettings,
    ViewMembers,
    AssignRoles,
    ViewTeams,
    ManageTeams,
    ManageCategories,
    ImportData,
    ViewLocations,
    ManageLocations,
    ViewAssets,
    ManageAssets,
    ManageLabels,
    ViewAssetNames,
    CreateRequests,
    ViewWorkOrders,
    ManageWorkOrders,
    ManageSla,
    ViewReports,

    /// <summary>Reads and decides what people ask about their own data.</summary>
    ManagePersonalData,
}

/// <summary>Something that gives permissions at one facility, or in the whole organization without a facility.</summary>
public abstract record AccessGrant(Guid? FacilityId)
{
    /// <summary>Everything that it gives.</summary>
    internal abstract IReadOnlySet<Permission> Permissions { get; }
}

/// <summary>A role at one facility, or in the whole organization when there is no facility.</summary>
public sealed record Grant(Role Role, Guid? FacilityId) : AccessGrant(FacilityId)
{
    internal override IReadOnlySet<Permission> Permissions => AccessRules.PermissionsOf(Role);
}

/// <summary>An own role of the organization. It gives permissions and never makes an administrator or a technician.</summary>
public sealed record ProfileGrant(IReadOnlySet<Permission> Given, Guid? FacilityId) : AccessGrant(FacilityId)
{
    internal override IReadOnlySet<Permission> Permissions => Given;
}

/// <summary>The role matrix. Everything that is not listed is denied.</summary>
public static class AccessRules
{
    private static readonly Dictionary<Role, HashSet<Permission>> RolePermissions = new()
    {
        [Role.OrgAdmin] = [.. Enum.GetValues<Permission>()],
        [Role.FacilityAdmin] =
        [
            Permission.ViewMembers, Permission.AssignRoles, Permission.ViewTeams, Permission.ManageTeams,
            Permission.ViewLocations, Permission.ManageLocations, Permission.ViewAssets, Permission.ManageAssets,
            Permission.ManageLabels, Permission.ViewAssetNames, Permission.CreateRequests,
            Permission.ViewWorkOrders, Permission.ManageWorkOrders, Permission.ViewReports,
        ],
        [Role.Planner] =
        [
            Permission.ViewTeams, Permission.ViewLocations, Permission.ViewAssets, Permission.ManageAssets,
            Permission.ManageLabels, Permission.ViewAssetNames, Permission.CreateRequests,
            Permission.ViewWorkOrders, Permission.ManageWorkOrders, Permission.ViewReports,
        ],
        [Role.Technician] =
        [
            Permission.ViewLocations, Permission.ViewAssets, Permission.ViewAssetNames, Permission.CreateRequests,
            Permission.ViewWorkOrders,
        ],
        [Role.Requester] = [Permission.ViewAssetNames, Permission.CreateRequests],
    };

    /// <param name="grants">The grants of one active membership.</param>
    /// <param name="permission">The permission the action needs.</param>
    /// <param name="facilityId">The facility of the resource, or null for one that belongs to the organization.</param>
    public static bool IsAllowed(IEnumerable<AccessGrant> grants, Permission permission, Guid? facilityId) =>
        grants.Any(grant => grant.Permissions.Contains(permission)
            && (grant.FacilityId is null || grant.FacilityId == facilityId));

    /// <summary>Tells where the grants give a permission, or null when they give it nowhere.</summary>
    public static AccessScope? ScopeOf(IEnumerable<AccessGrant> grants, Permission permission)
    {
        var matching = grants.Where(grant => grant.Permissions.Contains(permission))
            .Select(grant => grant.FacilityId).ToList();
        if (matching.Count == 0)
        {
            return null;
        }

        return new AccessScope(
            matching.Contains(null) ? null : [.. matching.OfType<Guid>().Distinct().Order()]);
    }

    /// <summary>
    /// Tells whether somebody has everything that a grant gives, in every place where it gives it. Nobody hands on more than
    /// that (ADR-0065).
    /// </summary>
    public static bool Holds(IReadOnlyCollection<AccessGrant> own, AccessGrant wanted) =>
        wanted.Permissions.All(permission => IsAllowed(own, permission, wanted.FacilityId));

    internal static IReadOnlySet<Permission> PermissionsOf(Role role) => RolePermissions[role];

    internal static List<Role> RolesWith(Permission permission) =>
        [.. RolePermissions.Where(role => role.Value.Contains(permission)).Select(role => role.Key)];

    /// <summary>Lists every permission that the grants give, with its scope.</summary>
    public static IReadOnlyList<PermissionScope> Summarize(IReadOnlyCollection<AccessGrant> grants) =>
    [
        .. from permission in Enum.GetValues<Permission>()
           let scope = ScopeOf(grants, permission)
           where scope is not null
           select new PermissionScope(permission, scope.FacilityIds),
    ];
}
