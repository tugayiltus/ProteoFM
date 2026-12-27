using ProteoFM.Modules.Identity;

namespace ProteoFM.UnitTests;

public sealed class AccessScopeTests
{
    private static readonly Guid SiteA = Guid.NewGuid();
    private static readonly Guid SiteB = Guid.NewGuid();

    [Fact]
    public void GrantsAtTwoFacilitiesAreNotCombined()
    {
        Grant[] grants = [new(Role.Planner, SiteA), new(Role.Technician, SiteB)];

        var manage = AccessRules.ScopeOf(grants, Permission.ManageAssets);
        var view = AccessRules.ScopeOf(grants, Permission.ViewAssets);

        Assert.NotNull(manage);
        Assert.False(manage.IsWholeOrganization);
        Assert.True(manage.Includes(SiteA));
        Assert.False(manage.Includes(SiteB));
        Assert.NotNull(view);
        Assert.True(view.Includes(SiteA) && view.Includes(SiteB));
        Assert.False(view.IsWholeOrganization);
    }

    [Fact]
    public void AGrantWithoutFacilityCoversTheWholeOrganization()
    {
        var scope = AccessRules.ScopeOf(
            [new Grant(Role.Technician, SiteA), new Grant(Role.OrgAdmin, null)], Permission.ViewAssets);

        Assert.NotNull(scope);
        Assert.True(scope.IsWholeOrganization);
        Assert.True(scope.Includes(SiteB));
    }

    [Fact]
    public void APermissionThatNoGrantGivesHasNoScope()
    {
        Assert.Null(AccessRules.ScopeOf([new Grant(Role.Requester, SiteA)], Permission.ViewAssets));
        Assert.Null(AccessRules.ScopeOf([], Permission.ViewAssetNames));
    }
}
