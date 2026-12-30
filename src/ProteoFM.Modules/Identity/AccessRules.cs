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

    /// <summary>Decides whether a held batch is released or rejected.</summary>
    DecideQualityHolds,

    /// <summary>Looks at parts and at what the stores have of them.</summary>
    ViewStock,

    /// <summary>Sees what a part costs.</summary>
    ViewStockCosts,

    /// <summary>Puts delivered parts into a store, and decides about proposed orders.</summary>
    ReceiveStock,

    /// <summary>Hands parts out for work and takes them back.</summary>
    IssueStock,
    TransferStock,
    CountStock,

    /// <summary>Keeps the stores of a facility, and in the whole organization the catalogue of parts.</summary>
    ManageParts,

    /// <summary>Sees the vendors that work at a facility, with their contracts and ratings.</summary>
    ViewVendors,

    /// <summary>Keeps vendors and contracts, and invites their people into the vendor portal.</summary>
    ManageVendors,

    /// <summary>Asks for parts to be bought. It buys nothing.</summary>
    RequestPurchases,

    /// <summary>Compares offers, and writes and sends orders. It approves none of them.</summary>
    ManagePurchases,

    /// <summary>Decides about the orders of others.</summary>
    ApprovePurchases,

    /// <summary>Sets rates and budgets, and writes cost that no work counts by itself.</summary>
    ManageCosts,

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

    /// <summary>Sees where people are who share their position during a shift. No role below the administrator has it.</summary>
    ViewLiveLocations,

    /// <summary>Connects outside systems, and sees what they send and get (ADR-0076). Only the administrator has it.</summary>
    ManageIntegrations,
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
            Permission.DecideQualityHolds,
            Permission.ViewStock, Permission.ViewStockCosts, Permission.ReceiveStock, Permission.IssueStock,
            Permission.TransferStock, Permission.CountStock, Permission.ManageParts,
            Permission.ViewVendors, Permission.ManageVendors, Permission.RequestPurchases, Permission.ManagePurchases,
            Permission.ApprovePurchases, Permission.ManageCosts,
            Permission.ManageVisitors,
            Permission.RequestWorkPermits, Permission.ApproveWorkPermits, Permission.StartWorkPermits,
            Permission.ApproveEnvironmentLimits,
        ],
        [Role.Planner] =
        [
            Permission.ViewTeams, Permission.ViewLocations, Permission.ViewAssets, Permission.ManageAssets,
            Permission.ManageLabels, Permission.ViewAssetNames, Permission.CreateRequests,
            Permission.ViewWorkOrders, Permission.ManageWorkOrders, Permission.ViewReports,
            Permission.ViewStock, Permission.ViewStockCosts, Permission.ViewVendors,
            Permission.RequestPurchases,
            Permission.RequestWorkPermits, Permission.StartWorkPermits,
        ],
        [Role.Technician] =
        [
            Permission.ViewLocations, Permission.ViewAssets, Permission.ViewAssetNames, Permission.CreateRequests,
            Permission.ViewWorkOrders, Permission.ViewStock, Permission.RequestPurchases,
            Permission.RequestWorkPermits, Permission.StartWorkPermits,
        ],
        [Role.Requester] = [Permission.ViewAssetNames, Permission.CreateRequests],
        [Role.StoreKeeper] =
        [
            Permission.ViewLocations, Permission.ViewAssetNames, Permission.CreateRequests, Permission.ViewStock,
            Permission.ViewStockCosts, Permission.ReceiveStock, Permission.IssueStock, Permission.TransferStock,
            Permission.CountStock, Permission.RequestPurchases,
        ],
        [Role.Purchaser] =
        [
            Permission.ViewLocations, Permission.ViewAssetNames, Permission.CreateRequests, Permission.ViewStock,
            Permission.ViewStockCosts, Permission.ViewVendors, Permission.ManageVendors,
            Permission.RequestPurchases, Permission.ManagePurchases,
        ],
        [Role.SecurityGuard] =
        [
            Permission.ViewLocations, Permission.ViewAssetNames, Permission.CreateRequests, Permission.HandleIncidents,
            Permission.ManageVisitors,
        ],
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
