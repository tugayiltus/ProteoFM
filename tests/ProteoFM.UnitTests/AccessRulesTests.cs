using ProteoFM.Modules.Identity;

namespace ProteoFM.UnitTests;

public sealed class AccessRulesTests
{
    private const string AllRoles = "OrgAdmin FacilityAdmin Planner Technician Requester StoreKeeper Purchaser SecurityGuard";
    private static readonly Guid SiteA = Guid.NewGuid();
    private static readonly Guid SiteB = Guid.NewGuid();

    // The initial role matrix of the specification, section 03.
    public static TheoryData<Permission, string> Matrix => new()
    {
        { Permission.ManageMembers, "OrgAdmin" },
        { Permission.ManageOrgSettings, "OrgAdmin" },
        { Permission.ViewMembers, "OrgAdmin FacilityAdmin" },
        { Permission.AssignRoles, "OrgAdmin FacilityAdmin" },
        { Permission.ViewTeams, "OrgAdmin FacilityAdmin Planner" },
        { Permission.ManageTeams, "OrgAdmin FacilityAdmin" },
        { Permission.ManageCategories, "OrgAdmin" },
        { Permission.ImportData, "OrgAdmin" },
        { Permission.ViewLocations, "OrgAdmin FacilityAdmin Planner Technician StoreKeeper Purchaser SecurityGuard" },
        { Permission.ManageLocations, "OrgAdmin FacilityAdmin" },
        { Permission.ViewAssets, "OrgAdmin FacilityAdmin Planner Technician" },
        { Permission.ManageAssets, "OrgAdmin FacilityAdmin Planner" },
        { Permission.ManageLabels, "OrgAdmin FacilityAdmin Planner" },
        { Permission.ViewAssetNames, AllRoles },
        { Permission.CreateRequests, AllRoles },
        { Permission.ViewWorkOrders, "OrgAdmin FacilityAdmin Planner Technician" },
        { Permission.ManageWorkOrders, "OrgAdmin FacilityAdmin Planner" },
        { Permission.ManageSla, "OrgAdmin" },
        { Permission.ViewReports, "OrgAdmin FacilityAdmin Planner" },
        { Permission.ManagePersonalData, "OrgAdmin" },
        { Permission.DecideQualityHolds, "OrgAdmin FacilityAdmin" },
        { Permission.ViewStock, "OrgAdmin FacilityAdmin Planner Technician StoreKeeper Purchaser" },
        { Permission.ViewStockCosts, "OrgAdmin FacilityAdmin Planner StoreKeeper Purchaser" },
        { Permission.ReceiveStock, "OrgAdmin FacilityAdmin StoreKeeper" },
        { Permission.IssueStock, "OrgAdmin FacilityAdmin StoreKeeper" },
        { Permission.TransferStock, "OrgAdmin FacilityAdmin StoreKeeper" },
        { Permission.CountStock, "OrgAdmin FacilityAdmin StoreKeeper" },
        { Permission.ManageParts, "OrgAdmin FacilityAdmin" },
        { Permission.ViewVendors, "OrgAdmin FacilityAdmin Planner Purchaser" },
        { Permission.ManageVendors, "OrgAdmin FacilityAdmin Purchaser" },
        { Permission.RequestPurchases, "OrgAdmin FacilityAdmin Planner Technician StoreKeeper Purchaser" },
        { Permission.ManagePurchases, "OrgAdmin FacilityAdmin Purchaser" },
        { Permission.ApprovePurchases, "OrgAdmin FacilityAdmin" },
        { Permission.ManageCosts, "OrgAdmin FacilityAdmin" },
        { Permission.HandleIncidents, "OrgAdmin SecurityGuard" },
        { Permission.ManageVisitors, "OrgAdmin FacilityAdmin SecurityGuard" },
        { Permission.RequestWorkPermits, "OrgAdmin FacilityAdmin Planner Technician" },
        { Permission.ApproveWorkPermits, "OrgAdmin FacilityAdmin" },
        { Permission.StartWorkPermits, "OrgAdmin FacilityAdmin Planner Technician" },
        { Permission.ApproveEnvironmentLimits, "OrgAdmin FacilityAdmin" },
        { Permission.ViewLiveLocations, "OrgAdmin" },
        { Permission.ManageIntegrations, "OrgAdmin" },
    };

    [Fact]
    public void MatrixCoversEveryPermission() =>
        Assert.Equal(Enum.GetValues<Permission>().Order(), Matrix.Select(row => row.Data.Item1).Order());

    [Theory]
    [MemberData(nameof(Matrix))]
    public void RoleHasExactlyTheSpecifiedPermission(Permission permission, string allowedRoles)
    {
        var allowed = allowedRoles.Split(' ').Select(Enum.Parse<Role>).ToHashSet();
        foreach (var role in Enum.GetValues<Role>())
        {
            var isOrganizationWide = role == Role.OrgAdmin;
            Grant[] grants = [new(role, isOrganizationWide ? null : SiteA)];

            Assert.Equal(allowed.Contains(role), AccessRules.IsAllowed(grants, permission, SiteA));
            Assert.Equal(isOrganizationWide, AccessRules.IsAllowed(grants, permission, SiteB));
            Assert.Equal(isOrganizationWide, AccessRules.IsAllowed(grants, permission, null));
        }
    }

    [Fact]
    public void RolesAtDifferentSitesAreNotCombined()
    {
        Grant[] grants = [new(Role.Planner, SiteA), new(Role.Requester, SiteB)];

        Assert.True(AccessRules.IsAllowed(grants, Permission.ManageAssets, SiteA));
        Assert.False(AccessRules.IsAllowed(grants, Permission.ManageAssets, SiteB));
        Assert.True(AccessRules.IsAllowed(grants, Permission.CreateRequests, SiteB));
    }

    /// <summary>What somebody hands on is measured by what they have themselves, in the same place.</summary>
    [Fact]
    public void NobodyHoldsMoreThanTheirOwnGrantsGive()
    {
        AccessGrant[] own = [new Grant(Role.Planner, SiteA), Own(null, Permission.ViewAssets)];

        Assert.True(AccessRules.Holds(own, Own(SiteA, Permission.ManageWorkOrders, Permission.ViewAssets)));
        Assert.True(AccessRules.Holds(own, Own(null, Permission.ViewAssets)));
        Assert.True(AccessRules.Holds(own, new Grant(Role.Requester, SiteA)));
        Assert.False(AccessRules.Holds(own, Own(null, Permission.ManageWorkOrders)));
        Assert.False(AccessRules.Holds(own, Own(SiteB, Permission.ManageWorkOrders)));
        Assert.False(AccessRules.Holds(own, Own(SiteA, Permission.ManageLocations)));
        Assert.False(AccessRules.Holds(own, new Grant(Role.FacilityAdmin, SiteA)));
        Assert.False(AccessRules.Holds([], Own(SiteA, Permission.ViewAssets)));
    }

    [Fact]
    public void AnOwnRoleGivesItsPermissionsAndNoOther()
    {
        AccessGrant[] grants = [Own(SiteA, Permission.ManageAssets)];

        Assert.All(Enum.GetValues<Permission>(), permission => Assert.Equal(
            permission == Permission.ManageAssets, AccessRules.IsAllowed(grants, permission, SiteA)));
        Assert.False(AccessRules.IsAllowed(grants, Permission.ManageAssets, SiteB));
    }

    private static ProfileGrant Own(Guid? facilityId, params Permission[] permissions) => new(permissions.ToHashSet(), facilityId);

    [Fact]
    public void NoGrantMeansNoAccess() =>
        Assert.All(Enum.GetValues<Permission>(), permission =>
            Assert.False(AccessRules.IsAllowed([], permission, SiteA)));
}
