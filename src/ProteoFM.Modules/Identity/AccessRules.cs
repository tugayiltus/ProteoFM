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

    /// <summary>Opens the incidents of the security with their files, answers them and hands them over (ADR-0066).</summary>
    HandleIncidents,

    /// <summary>Writes down who visits a facility.</summary>
    ManageVisitors,

    /// <summary>Asks for a permit for dangerous work (ADR-0069).</summary>
    RequestWorkPermits,

    /// <summary>Reviews, approves, refuses and closes the permits of others.</summary>
    ApproveWorkPermits,

    /// <summary>Opens the place for the crew under an approved permit, and gives it back.</summary>
    StartWorkPermits,

    /// <summary>Approves or refuses the limits that somebody else wrote for an environmental obligation (ADR-0071).</summary>
    ApproveEnvironmentLimits,
}

/// <summary>A role at one facility, or in the whole organization when there is no facility.</summary>
public sealed record Grant(Role Role, Guid? FacilityId);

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
            Permission.ManageVisitors, Permission.RequestWorkPermits, Permission.ApproveWorkPermits,
            Permission.StartWorkPermits, Permission.ApproveEnvironmentLimits,
        ],
        [Role.Planner] =
        [
            Permission.ViewTeams, Permission.ViewLocations, Permission.ViewAssets, Permission.ManageAssets,
            Permission.ManageLabels, Permission.ViewAssetNames, Permission.CreateRequests,
            Permission.ViewWorkOrders, Permission.ManageWorkOrders, Permission.ViewReports,
            Permission.RequestWorkPermits, Permission.StartWorkPermits,
        ],
        [Role.Technician] =
        [
            Permission.ViewLocations, Permission.ViewAssets, Permission.ViewAssetNames, Permission.CreateRequests,
            Permission.ViewWorkOrders, Permission.RequestWorkPermits, Permission.StartWorkPermits,
        ],
        [Role.Requester] = [Permission.ViewAssetNames, Permission.CreateRequests],
        [Role.SecurityGuard] =
        [
            Permission.ViewLocations, Permission.ViewAssetNames, Permission.CreateRequests, Permission.HandleIncidents,
            Permission.ManageVisitors,
        ],
    };

    /// <param name="grants">The grants of one active membership.</param>
    /// <param name="permission">The permission the action needs.</param>
    /// <param name="facilityId">The facility of the resource, or null for one that belongs to the organization.</param>
    public static bool IsAllowed(IEnumerable<Grant> grants, Permission permission, Guid? facilityId) =>
        grants.Any(grant => RolePermissions[grant.Role].Contains(permission)
            && (grant.FacilityId is null || grant.FacilityId == facilityId));

    /// <summary>Tells where the grants give a permission, or null when they give it nowhere.</summary>
    public static AccessScope? ScopeOf(IEnumerable<Grant> grants, Permission permission)
    {
        var matching = grants.Where(grant => RolePermissions[grant.Role].Contains(permission))
            .Select(grant => grant.FacilityId).ToList();
        if (matching.Count == 0)
        {
            return null;
        }

        return new AccessScope(
            matching.Contains(null) ? null : [.. matching.OfType<Guid>().Distinct().Order()]);
    }

    internal static List<Role> RolesWith(Permission permission) =>
        [.. RolePermissions.Where(role => role.Value.Contains(permission)).Select(role => role.Key)];

    /// <summary>Lists every permission that the grants give, with its scope.</summary>
    public static IReadOnlyList<PermissionScope> Summarize(IReadOnlyCollection<Grant> grants) =>
    [
        .. from permission in Enum.GetValues<Permission>()
           let scope = ScopeOf(grants, permission)
           where scope is not null
           select new PermissionScope(permission, scope.FacilityIds),
    ];
}
