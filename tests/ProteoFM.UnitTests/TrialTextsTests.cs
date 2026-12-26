using ProteoFM.Modules.Trials;

namespace ProteoFM.UnitTests;

public sealed class TrialTextsTests
{
    private const int Assets = 3;
    private const int Work = 5;

    [Fact]
    public void TheSamplesHaveTextsInTheLanguagesOfTheInterface()
    {
        Assert.Equal(["de", "en", "es", "fr", "tr"], SampleTexts.Languages.Keys.Order(StringComparer.Ordinal));
        Assert.All(SampleTexts.Languages.Values, texts =>
        {
            Assert.Equal((Assets, Work), (texts.Assets.Count, texts.Work.Count));
            Assert.All(
                [texts.Facility, texts.Building, texts.Room, texts.Category, .. texts.Assets,
                    .. texts.Work.SelectMany(work => new[] { work.Title, work.Description })],
                text => Assert.False(string.IsNullOrWhiteSpace(text)));
        });
    }

    [Theory]
    [InlineData(false, 0, TrialState.NotOffered)]
    [InlineData(true, 0, TrialState.Running)]
    [InlineData(true, 1, TrialState.Ended)]
    public void TheMomentOfTheEndBelongsToTheTimeAfterIt(bool enabled, int ticksAfterTheLastMoment, TrialState expected)
    {
        var end = new DateTimeOffset(2026, 1, 31, 0, 0, 0, TimeSpan.Zero);
        var period = new TrialPeriod
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            StartedAt = end.AddDays(-1),
            EndsAt = end,
            DataKeptUntil = null,
            StartedBy = Guid.NewGuid(),
        };
        var options = new TrialOptions { Enabled = enabled, AtEnd = TrialEnd.ReadOnly };

        var state = TrialRules.StateOf(options, period, end.AddTicks(ticksAfterTheLastMoment - 1));

        Assert.Equal(expected, state);
        Assert.Equal(expected is not TrialState.Ended, TrialRules.CanWrite(options, state));
    }
}
