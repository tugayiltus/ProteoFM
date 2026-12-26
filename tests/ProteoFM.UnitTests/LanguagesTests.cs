using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class LanguagesTests
{
    [Theory]
    [InlineData("de", "fr", "es", "de")]
    [InlineData(null, "fr", "es", "fr")]
    [InlineData(null, null, "es", "es")]
    [InlineData(null, null, null, "tr")]
    [InlineData("xx", "../fr", "es", "es")]
    public void TheFirstSupportedWishCounts(string? saved, string? browser, string? organization, string expected) =>
        Assert.Equal(expected, Languages.Choose(saved, browser, organization));

    [Theory]
    [InlineData("de-AT", "de")]
    [InlineData("TR", "tr")]
    [InlineData("*", null)]
    [InlineData("ja", null)]
    [InlineData("en\r\nX-Other: 1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ATagIsReadFromTheFixedList(string? tag, string? expected) => Assert.Equal(expected, Languages.Find(tag));
}
