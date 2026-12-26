using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Procedures;

using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class InspectionResultTests
{
    [Fact]
    public void NotApplicableLeavesTheDivisor()
    {
        var result = ResultOf(
            [Item(1), Item(2), Item(3)],
            Yes(1), Yes(2), new NotApplicableAnswer(Id(3), "There is no third filter."));

        Assert.Equal(2, result.HighestPoints);
        Assert.Equal(2m, result.Points);
        Assert.Equal(100m, result.Score);
    }

    [Fact]
    public void WithoutADivisorThereIsNoScore()
    {
        Assert.Null(ResultOf([Item(1)], new NotApplicableAnswer(Id(1), "There is no filter.")).Score);
        Assert.Null(ResultOf([YesNo(1)], Yes(1)).Score);
        Assert.Null(ResultOf([]).Score);
    }

    [Fact]
    public void ACriticalFailureCountsWhateverTheScore()
    {
        var result = ResultOf([Item(1) with { Weight = 99 }, Item(2) with { IsCritical = true }], Yes(1), No(2));
        var harmless = ResultOf([Item(1) with { Weight = 99 }, Item(2)], Yes(1), No(2));

        Assert.Equal(99m, result.Score);
        Assert.Equal([Id(2)], result.CriticalFieldIds);
        Assert.True(result.IsNonconforming);
        Assert.Equal([Id(2)], harmless.FailedFieldIds);
        Assert.False(harmless.IsNonconforming);
    }

    [Fact]
    public void WeightsAndPointsMakeTheScore()
    {
        var points = Score(3) with { Weight = 2 };

        // 1 of 1, 0 of 3, and half of 2.
        var result = ResultOf(
            [Item(1), Item(2) with { Weight = 3 }, points], Yes(1), No(2), new NumberAnswer(Id(3), 3));

        Assert.Equal(2m, result.Points);
        Assert.Equal(6, result.HighestPoints);
        Assert.Equal(33.33m, result.Score);
    }

    [Fact]
    public void AnItemWithoutAnAnswerStaysInTheDivisor()
    {
        var result = ResultOf([Item(1), Item(2)], Yes(1));

        Assert.Equal(50m, result.Score);
        Assert.Empty(result.FailedFieldIds);
    }

    [Fact]
    public void AHiddenItemDoesNotCount()
    {
        var result = ResultOf([Item(1), Item(2) with { VisibleWhen = Is(1, false) }], Yes(1), No(2));

        Assert.Equal(1, result.HighestPoints);
        Assert.Equal(100m, result.Score);
        Assert.Empty(result.FailedFieldIds);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(9, true)]
    public void ANumberFailsOutsideItsExpectedRange(int value, bool fails)
    {
        var pressure = Number(1) with { Expected = new ExpectedRange(1, 3), Weight = 1 };

        var result = ResultOf([pressure], new NumberAnswer(Id(1), value));

        Assert.Equal(fails ? 0m : 100m, result.Score);
        Assert.Equal(fails, result.FailedFieldIds.Contains(Id(1)));
    }

    [Fact]
    public void PassedAndFailedAreJudged()
    {
        var item = PassFail.Create(Id(1), ProcedurePhase.Work, "Filter", "Passed", "Failed") with { Weight = 1 };

        Assert.Equal(100m, ResultOf([item], new ChoiceAnswer(Id(1), [PassFail.PassedId])).Score);
        Assert.Equal([Id(1)], ResultOf([item], new ChoiceAnswer(Id(1), [PassFail.FailedId])).FailedFieldIds);
    }

    private static YesNoField Item(int id) => YesNo(id) with { Weight = 1, MayBeNotApplicable = true };

    private static BooleanAnswer Yes(int id) => new(Id(id), Value: true);

    private static BooleanAnswer No(int id) => new(Id(id), Value: false);

    private static InspectionResult ResultOf(ProcedureField[] fields, params ProcedureAnswer[] answers)
    {
        var procedure = Check([.. fields]);
        return InspectionResult.Of(procedure, answers, ProcedureEvaluator.Evaluate(procedure, answers));
    }
}
