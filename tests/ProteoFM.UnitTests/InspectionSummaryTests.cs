using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Procedures;

using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class InspectionSummaryTests
{
    /// <summary>Two questions that may stay empty are left, and a critical one failed. The three values stand apart.</summary>
    [Fact]
    public void TwelveOfFourteenAreEightySixPercent()
    {
        ProcedureField[] fields =
        [
            YesNo(1) with { IsRequired = true, IsCritical = true, Weight = 1 },
            .. Enumerable.Range(2, 11).Select(id => YesNo(id) with { IsRequired = true, Weight = 1 }),
            Text(13), Text(14),
        ];
        ProcedureAnswer[] answers =
            [.. Enumerable.Range(1, 12).Select(id => new BooleanAnswer(Id(id), Value: id != 1))];

        var summary = SummaryOf(fields, answers);
        var result = ResultOf(fields, answers);

        Assert.Equal(new InspectionCompletion(12, 14, 86), summary.Completion);
        Assert.Equal([Id(13), Id(14)], summary.Unanswered.Select(question => question.FieldId));
        Assert.All(summary.Unanswered, question =>
        {
            Assert.Equal(GapReason.LeftEmpty, question.Reason);
            Assert.False(question.IsRequired);
            Assert.Equal("Remarks", question.Label);
        });
        Assert.Equal(91.67m, result.Score);
        Assert.True(result.IsNonconforming);
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(0, 3, 0)]
    [InlineData(1, 3, 33)]
    [InlineData(1, 8, 13)]
    [InlineData(299, 300, 99)]
    [InlineData(300, 300, 100)]
    public void OnlyACompleteFormHasHundredPercent(int answered, int applicable, int? percent) =>
        Assert.Equal(percent, InspectionCompletion.Of(answered, applicable).Percent);

    [Fact]
    public void AQuestionThatDoesNotApplyIsNeitherAnsweredNorOpen()
    {
        var summary = SummaryOf(
            [YesNo(1), YesNo(2) with { MayBeNotApplicable = true }, YesNo(3) with { VisibleWhen = Is(1, false) }, Picture(4)],
            new BooleanAnswer(Id(1), Value: true), new NotApplicableAnswer(Id(2), "There is no filter."));

        Assert.Equal(new InspectionCompletion(1, 1, 100), summary.Completion);
        Assert.Empty(summary.Unanswered);
        Assert.Equal("There is no filter.", Assert.Single(summary.NotApplicable).Reason);
    }

    [Fact]
    public void EveryGapNamesItsReason()
    {
        ProcedureField[] fields =
        [
            YesNo(1) with { IsRequired = true }, Text(2), Photo(3) with { IsRequired = true },
            YesNo(4) with { NeedsPhotoOnFailure = true, Weight = 1 }, Number(5) with { IsRequired = true },
        ];
        ProcedureAnswer[] answers = [new BooleanAnswer(Id(4), Value: false), new NumberAnswer(Id(5), 1_000_000)];
        var procedure = Check([.. fields]);

        var summary = InspectionSummary.Of(
            procedure, answers, ProcedureEvaluator.Evaluate(procedure, answers), [Id(3)], [Id(4)]);

        Assert.Equal(
            [GapReason.Required, GapReason.LeftEmpty, GapReason.FileRefused, GapReason.PhotoMissing, GapReason.NotValid],
            summary.Unanswered.Select(question => question.Reason));
        Assert.Equal([true, false, true, true, true], summary.Unanswered.Select(question => question.IsRequired));
        Assert.Equal(0, summary.Completion.Percent);
    }

    private static InspectionSummary SummaryOf(ProcedureField[] fields, params ProcedureAnswer[] answers)
    {
        var procedure = Check([.. fields]);
        return InspectionSummary.Of(procedure, answers, ProcedureEvaluator.Evaluate(procedure, answers), [], []);
    }

    private static InspectionResult ResultOf(ProcedureField[] fields, ProcedureAnswer[] answers)
    {
        var procedure = Check([.. fields]);
        return InspectionResult.Of(procedure, answers, ProcedureEvaluator.Evaluate(procedure, answers));
    }
}
