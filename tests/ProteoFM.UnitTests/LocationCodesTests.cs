using ProteoFM.Modules.Locations;

namespace ProteoFM.UnitTests;

public sealed class LocationCodesTests
{
    private const int Longest = 50;

    [Theory]
    [InlineData("B1-F1", "B2-F1")]
    [InlineData("B1.F1.A3", "B2.F1.A3")]
    [InlineData("F1", "B2-F1")]
    [InlineData("B10", "B2-B10")]
    [InlineData("B1", "B2-B1")]
    public void TheCodeOfTheCopyTakesThePlaceOfTheSource(string code, string expected) =>
        Assert.Equal(expected, LocationCodes.ForCopy(code, "B1", "B2", Longest, new HashSet<string>()));

    [Fact]
    public void ACodeInUseGetsTheNextNumber()
    {
        var taken = new HashSet<string> { "B2-F1", "B2-F1-2" };

        Assert.Equal("B2-F1-3", LocationCodes.ForCopy("B1-F1", "B1", "B2", Longest, taken));
        Assert.Equal("B2-F1-4", LocationCodes.ForCopy("F1", "B1", "B2", Longest, taken));
    }

    [Fact]
    public void ALongCodeIsCutAndStaysUnique()
    {
        var taken = new HashSet<string>();
        var first = LocationCodes.ForCopy(new string('x', Longest), "B1", "B2", Longest, taken);
        var second = LocationCodes.ForCopy(new string('x', Longest - 1), "B1", "B2", Longest, taken);

        Assert.Equal("B2-" + new string('x', Longest - 3), first);
        Assert.Equal("B2-" + new string('x', Longest - 5) + "-2", second);
    }

    [Fact]
    public void ACutLeavesNoHalfOfACharacter()
    {
        var code = LocationCodes.ForCopy("abc\U0001F3E2", "B1", "B2", 7, new HashSet<string>());

        Assert.Equal("B2-abc", code);
    }
}
