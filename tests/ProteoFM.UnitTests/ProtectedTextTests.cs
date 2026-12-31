using ProteoFM.Modules.Translations;

namespace ProteoFM.UnitTests;

public sealed class ProtectedTextTests
{
    [Theory]
    [InlineData("Replace seal PMP-0042 now.", "Replace seal [0] now.")]
    [InlineData("Set 3,5 bar and 80 °C.", "Set [0] and [1].")]
    [InlineData("Area 12 m² and 40 m³/h.", "Area [0] and [1].")]
    [InlineData("Keep below -5 °C at 230V.", "Keep below [0] at [1].")]
    [InlineData("Flow of 2 l/s on 2026-12-27 at 14:30.", "Flow of [0] on [1] at [2].")]
    [InlineData("Panel MCC-A, value in kPa.", "Panel [0], value in [1].")]
    [InlineData("See https://example.org/a1 or ask@example.org today.", "See [0] or [1] today.")]
    [InlineData("DN50/PN16 at 192.0.2.7.", "[0] at [1].")]
    [InlineData("Nothing to keep here.", "Nothing to keep here.")]
    public void CodesNumbersAndUnitsNeverReachTheProvider(string text, string masked)
    {
        var kept = new ProtectedText(text, [], []);

        Assert.Equal(masked, kept.Masked);
        Assert.Equal(text, kept.Restore(kept.Masked));
    }

    [Fact]
    public void NamesStayAndTermsTakeTheWordOfTheGlossary()
    {
        var kept = new ProtectedText(
            "Ada Demir: vana Tower B yanında.", ["Ada Demir", "Tower B", "Tower"], [KeyValuePair.Create("Vana", "valve")]);

        Assert.Equal("[0]: [1] [2] yanında.", kept.Masked);
        Assert.Equal("Ada Demir: valve next to Tower B.", kept.Restore("[ 0 ]: [1] next to [2]."));
    }

    [Fact]
    public void ANameInsideAnotherWordIsNoName() =>
        Assert.Equal("Canteen", new ProtectedText("Canteen", ["Cant"], []).Masked);

    [Theory]
    [InlineData("Turn at once.")]
    [InlineData("[0] and [0] at [1].")]
    [InlineData("[0] at [1] and [2].")]
    [InlineData("[0] at [1] for 5 minutes.")]
    [InlineData("[0] at [7].")]
    [InlineData("[0] at [99999999999999999999].")]
    public void ATranslationThatLostRepeatedOrInventedSomethingIsRefused(string translated) =>
        Assert.Null(new ProtectedText("PMP-1 at 5 bar.", [], []).Restore(translated));

    [Fact]
    public void ATextOfAPersonHasToKeepTheSameThings()
    {
        var kept = new ProtectedText("PMP-1 and PMP-1 at 5 bar, vana.", [], [KeyValuePair.Create("vana", "valve")]);

        Assert.True(kept.StandsIn("With 5 bar: PMP-1, PMP-1 and the valves."));
        Assert.False(kept.StandsIn("PMP-1 at 5 bar, valve."));
        Assert.False(kept.StandsIn("PMP-1 and PMP-1 at 15 bar, valve."));
    }

    [Theory]
    [InlineData("Release at 3 mm, then set 12 bar.")]
    [InlineData("Set 12 bar and\nrelease at 3 mm!")]
    public void TheSameValuesInAnotherOrderAreAccepted(string text) =>
        Assert.True(new ProtectedText("Set 12 bar, release at 3 mm.", [], []).StandsIn(text));

    [Theory]
    [InlineData("Set -12 bar.")]
    [InlineData("Set −12 bar.")]
    [InlineData("Set –12 bar.")]
    [InlineData("Set ~12 bar.")]
    [InlineData("Set >= 12 bar.")]
    [InlineData("Set 1.12 bar.")]
    [InlineData("Set .12 bar.")]
    [InlineData("Set 112 bar.")]
    [InlineData("Set 120 bar.")]
    [InlineData("Set 12.5 bar.")]
    [InlineData("Set 12½ bar.")]
    [InlineData("Set 1.2 bar.")]
    [InlineData("Set 12 bar and 12 bar.")]
    [InlineData("Set 12 bar in 3 steps.")]
    [InlineData("Set 12 mbar.")]
    [InlineData("Set 12 barg.")]
    [InlineData("Set 12 kPa.")]
    [InlineData("Set 12.")]
    [InlineData("Set bar.")]
    [InlineData("Set 12 bar kPa.")]
    public void AChangedValueIsRefused(string text) =>
        Assert.False(new ProtectedText("Set 12 bar.", [], []).StandsIn(text));

    [Theory]
    [InlineData("Hold 1.5 mm.", "Hold 1,5 mm.")]
    [InlineData("Hold 1.5 mm.", "Hold 15 mm.")]
    [InlineData("Hold 1.5 mm.", "Hold 1. 5 mm.")]
    [InlineData("Hold -5 °C.", "Hold 5 °C.")]
    [InlineData("Hold -5 °C.", "Hold --5 °C.")]
    [InlineData("Take 5 µg.", "Take 5 mg.")]
    [InlineData("Take 5 μm.", "Take 5 μg.")]
    [InlineData("Take 5 kΩ.", "Take 5 Ω.")]
    public void ANumberWrittenInAnotherWayIsRefused(string text, string changed)
    {
        var kept = new ProtectedText(text, [], []);

        Assert.True(kept.StandsIn(text));
        Assert.False(kept.StandsIn(changed));
    }

    [Theory]
    [InlineData("Set -[0].")]
    [InlineData("Set − [0].")]
    [InlineData("Set 1[0].")]
    [InlineData("Set 1.[0].")]
    [InlineData("Set [0]½.")]
    [InlineData("Set [0] kPa.")]
    public void ASignOrADigitBesideAMarkIsRefused(string translated) =>
        Assert.Null(new ProtectedText("Set 12 bar.", [], []).Restore(translated));

    [Fact]
    public void AWordOfTheGlossaryMayBeACodeOrHaveADigit()
    {
        var kept = new ProtectedText(
            "Pano 3 bar, PMP-1, kademe iki.", [],
            [KeyValuePair.Create("pano", "MDB-A"), KeyValuePair.Create("kademe iki", "stage 2")]);

        Assert.Equal("MDB-A 3 bar, PMP-1, stage 2.", kept.Restore("[0] [1], [2], [3]."));
        Assert.True(kept.StandsIn("At stage 2 of the MDB-A: PMP-1 and 3 bar."));
        Assert.False(kept.StandsIn("MDB-A, MDB-A: PMP-1 and 3 bar."));
        Assert.False(kept.StandsIn("MDB-A: PMP-1 and 2 bar, stage 2."));
    }

    [Fact]
    public void ATextWithoutWordsNeedsNoProvider()
    {
        Assert.False(new ProtectedText("PMP-1: 5 bar", [], []).HasWords);
        Assert.True(new ProtectedText("PMP-1 leaks", [], []).HasWords);
    }
}
