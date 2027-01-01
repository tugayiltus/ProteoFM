using ProteoFM.Modules.Assistance;

namespace ProteoFM.UnitTests;

/// <summary>When words name an asset clearly enough to go on without a question (A29).</summary>
public sealed class AssetMatcherTests
{
    [Theory]
    [InlineData("The hydraulic press loses oil.", true)]
    [InlineData("HYDRAULIC PRESS: oil", true)]
    [InlineData("pr-100 loses oil", true)]
    [InlineData("The hydraulic presses lose oil.", false)]
    [InlineData("Order XPR-1000", false)]
    [InlineData("The press loses oil.", false)]
    public void OnlyAWholeNameOrCodeIsClear(string text, bool isClear) => Assert.Equal(
        isClear, AssetMatcher.Score("PR-100", "Hydraulic press", text, label: null, 0) >= AssetMatcher.Certain);

    [Fact]
    public void AShortNumberIsOnlyAHint() =>
        Assert.True(AssetMatcher.Score("12", "Lift", "Come at 12 please", label: null, 0) < AssetMatcher.Certain);

    [Theory]
    [InlineData("Isıtma kazanı", "ISITMA KAZANI bozuk")]
    [InlineData("İstanbul fırını", "istanbul firini bozuk")]
    public void TheTurkishLettersIAreOneLetter(string name, string text) =>
        Assert.True(AssetMatcher.Score("K-100", name, text, label: null, 0) >= AssetMatcher.Certain);

    [Theory]
    [InlineData(0.9, true)]
    [InlineData(0.4, false)]
    public void ALabelOfTheServerCountsAsMuchAsTheServerIsSure(double confidence, bool isClear) => Assert.Equal(
        isClear,
        AssetMatcher.Score("PR-100", "Hydraulic press", "It loses oil.", " hydraulic PRESS ", confidence) >= AssetMatcher.Certain);
}
