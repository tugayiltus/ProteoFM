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
    public static bool IsAllowed(IEnumerable<Grant> grants, Permission permission, Guid? facilityId) =>
        grants.Any(grant => RolePermissions[grant.Role].Contains(permission)
            && (grant.FacilityId is null || grant.FacilityId == facilityId));
}
