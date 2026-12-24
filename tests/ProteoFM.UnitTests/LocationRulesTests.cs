using ProteoFM.Modules.Locations;

namespace ProteoFM.UnitTests;

public sealed class LocationRulesTests
{
    [Theory]
    [InlineData(LocationKind.Facility, "")]
    [InlineData(LocationKind.Building, "Facility")]
    [InlineData(LocationKind.Floor, "Facility Building")]
    [InlineData(LocationKind.Area, "Facility Building Floor Area")]
    public void AKindFitsOnlyBelowTheseParents(LocationKind child, string parents) =>
        Assert.Equal(
            parents,
            string.Join(' ', Enum.GetValues<LocationKind>().Where(parent => LocationRules.CanContain(parent, child))));
}
