using ProteoFM.Modules.Reliability;
using Xunit;

namespace ProteoFM.UnitTests;

public sealed class EffectivenessTests
{
    private static readonly ProductionTime Shift = new(480, 700, 630, 100, "piece", DownMinutes: 48);

    [Fact]
    public void TheFiguresAreTheProductOfTheThreeParts()
    {
        var figures = EffectivenessMethod.Calculate([Shift]);

        Assert.Empty(figures.Missing);
        Assert.Equal((0.9m, 0.9722m, 0.9m, 0.7875m),
            (figures.Availability, figures.Performance, figures.Quality, figures.Effectiveness));
    }

    [Fact]
    public void AMissingPartIsNamedAndGivesNoFigure()
    {
        AssertMissing(EffectivenessPart.PlannedTime, Shift with { PlannedMinutes = null });
        AssertMissing(EffectivenessPart.GoodAmount, Shift with { Good = null });
        AssertMissing(EffectivenessPart.IdealRate, Shift with { IdealPerHour = null });
        AssertMissing(EffectivenessPart.ProducedAmount, Shift with { Produced = null, Good = null });
        AssertMissing(EffectivenessPart.ProducedAmount, Shift with { Produced = 0, Good = 0 });
        AssertMissing(EffectivenessPart.RunningTime, Shift with { DownMinutes = 480 });
        AssertMissing(EffectivenessPart.SingleUnit, Shift, Shift with { Unit = "kg" });
        AssertMissing(EffectivenessPart.IdealRate, Shift, Shift with { IdealPerHour = null });
    }

    [Fact]
    public void WithoutRecordsEveryPartIsMissing() =>
        Assert.Equal(
            [
                EffectivenessPart.PlannedTime, EffectivenessPart.ProducedAmount, EffectivenessPart.GoodAmount,
                EffectivenessPart.IdealRate,
            ],
            EffectivenessMethod.Calculate([]).Missing);

    private static void AssertMissing(EffectivenessPart part, params ProductionTime[] records)
    {
        var figures = EffectivenessMethod.Calculate(records);

        Assert.Contains(part, figures.Missing);
        Assert.Equal(
            (null, null, null, null),
            (figures.Availability, figures.Performance, figures.Quality, figures.Effectiveness));
    }
}
