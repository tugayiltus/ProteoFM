using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S4 (ADR-0068): the value of an asset is a calculation for planning.</summary>
public sealed class AssetValueTests(DatabaseFixture database) : CostTestBase(database)
{
    private const string Straight = "method=StraightLine&cost=1200&currency=TRY&months=12&period=Month&startsOn=";

    /// <summary>S4-E: the calculated value makes no accounting entry. It writes nothing at all.</summary>
    [Fact]
    public async Task TheCalculationWritesNothing()
    {
        var start = Today.AddMonths(-3);
        var value = await Admin.ReadAsync(
            $"assets/{Machine}/depreciation?{Straight}{Text(start)}&renewsOn={Text(start.AddMonths(6))}&renewalPrice=2400");

        Assert.Equal(900, NumberOf(value, "netValue"));
        Assert.Equal(12, value.GetProperty("steps").GetArrayLength());
        var renewal = value.GetProperty("renewal");
        Assert.Equal(
            (600m, 100m, 200m),
            (NumberOf(renewal, "netValue"), NumberOf(renewal, "monthlyCostUntilThen"), NumberOf(renewal, "monthlyCostAfter")));
        Assert.True(await HasNoCostAsync(Admin));
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"assets/{Machine}/events")));
    }

    [Fact]
    public async Task TheValueNeedsTheRightToSeeCostAtTheSite()
    {
        var path = $"assets/{Machine}/depreciation?{Straight}{Text(Today)}";
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;

        Assert.Equal(Forbidden, (await Technician.GetAsync(path)).Refusal);
        Assert.Equal(NotFound, (await head.GetAsync(path)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync(path)).Status);
    }

    [Theory]
    [InlineData("&residual=1200", "residual")]
    [InlineData("&factor=0.5", "factor")]
    [InlineData("&renewalPrice=5", "renewalPrice")]
    [InlineData("&renewsOn=2000-01-01&renewalPrice=5", "renewsOn")]
    public async Task ImpossibleTermsAreRefused(string more, string field) =>
        Assert.Equal(
            [field], (await Admin.GetAsync($"assets/{Machine}/depreciation?{Straight}{Text(Today)}{more}")).Fields);
}
