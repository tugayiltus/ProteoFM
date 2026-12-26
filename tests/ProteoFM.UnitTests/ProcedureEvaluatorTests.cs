using System.Globalization;
using ProteoFM.Modules.Procedures;
using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class ProcedureEvaluatorTests
{
    [Fact]
    public void AFailedStepAsksForAPhoto()
    {
        var procedure = Check(
            PassFail.Create(Id(1), ProcedurePhase.Work, "Filter", "Passed", "Failed") with { IsRequired = true },
            Photo(2) with { RequiredWhen = Has(1, PassFail.FailedId) });

        var passed = Evaluate(procedure, new ChoiceAnswer(Id(1), [PassFail.PassedId]));
        var failed = Evaluate(procedure, new ChoiceAnswer(Id(1), [PassFail.FailedId]));

        Assert.Equal(Visible(2, isRequired: false), passed.Fields[1]);
        Assert.Equal(Visible(2, isRequired: true, AnswerFault.Missing), failed.Fields[1]);
    }

    [Fact]
    public void AnAnswerThatIsHiddenNowCountsForNothingInLaterConditions()
    {
        var procedure = Check(
            YesNo(1),
            Checkbox(2) with { IsRequired = true, VisibleWhen = Is(1, true) },
            Text(3) with { IsRequired = true, VisibleWhen = Is(2, true) },
            Text(4) with { RequiredWhen = Answered(2) });
        ProcedureAnswer[] old = [new BooleanAnswer(Id(2), true), new TextAnswer(Id(3), "Old")];

        var shown = Evaluate(procedure, [new BooleanAnswer(Id(1), true), .. old]);
        var hidden = Evaluate(procedure, [new BooleanAnswer(Id(1), false), .. old]);

        Assert.All(shown.Fields, field => Assert.True(field.IsVisible));
        Assert.Equal(AnswerFault.Missing, shown.Fields[3].Fault);
        Assert.Equal([Visible(1, isRequired: false), Hidden(2), Hidden(3), Visible(4, isRequired: false)], hidden.Fields.AsEnumerable());
    }

    [Fact]
    public void AWrongAnswerInAHiddenFieldIsNoFault()
    {
        var procedure = Check(YesNo(1), Number(2) with { VisibleWhen = Is(1, true) });

        var evaluation = Evaluate(procedure, new NumberAnswer(Id(2), 1000), new NumberAnswer(Id(2), 2000));

        Assert.Equal(Hidden(2), evaluation.Fields[1]);
    }

    [Fact]
    public void AClearNoIsAnAnswer()
    {
        var procedure = Check(Checkbox(1) with { IsRequired = true }, Text(2) with { VisibleWhen = Is(1, false) });

        var none = Evaluate(procedure);
        var no = Evaluate(procedure, new BooleanAnswer(Id(1), false));

        Assert.Equal([Visible(1, isRequired: true, AnswerFault.Missing), Hidden(2)], none.Fields.AsEnumerable());
        Assert.Equal([Visible(1, isRequired: true), Visible(2, isRequired: false)], no.Fields.AsEnumerable());
    }

    [Fact]
    public void BlankTextAndAnEmptyChoiceAreNoAnswer()
    {
        var procedure = Check(Text(1) with { IsRequired = true }, Multiple(2) with { IsRequired = true });

        var evaluation = Evaluate(procedure, new TextAnswer(Id(1), "  "), new ChoiceAnswer(Id(2), []));

        Assert.All(evaluation.Fields, field => Assert.Equal(AnswerFault.Missing, field.Fault));
    }

    [Theory]
    [InlineData("-0.5", null)]
    [InlineData("12.5", null)]
    [InlineData("12.50", null)]
    [InlineData("12.6", AnswerFault.OutsideLimits)]
    [InlineData("-0.6", AnswerFault.OutsideLimits)]
    [InlineData("1.25", AnswerFault.TooPrecise)]
    public void ANumberKeepsItsLimitsAndPrecisionInEveryCulture(string value, AnswerFault? fault)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "tr-TR", "en-US", "ar-SA" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                var definition = ProcedureJson.Read(ProcedureJson.Write(Define(Number(1))));
                Assert.True(CheckedProcedure.TryCreate(definition, out var procedure, out _));

                var answer = new NumberAnswer(Id(1), decimal.Parse(value, CultureInfo.InvariantCulture));

                Assert.Equal(fault, Assert.Single(Evaluate(procedure, answer).Fields).Fault);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(NumberComparison.Equal, false, true, false)]
    [InlineData(NumberComparison.Less, true, false, false)]
    [InlineData(NumberComparison.LessOrEqual, true, true, false)]
    [InlineData(NumberComparison.Greater, false, false, true)]
    [InlineData(NumberComparison.GreaterOrEqual, false, true, true)]
    public void AComparisonReadsTheAnswerOnItsLeft(NumberComparison comparison, bool below, bool same, bool above)
    {
        var procedure = Check(Number(1), Text(2) with { VisibleWhen = Compare(1, comparison, 2.5m) });

        bool IsVisible(decimal value) => Evaluate(procedure, new NumberAnswer(Id(1), value)).Fields[1].IsVisible;

        Assert.Equal((below, same, above), (IsVisible(2.4m), IsVisible(2.50m), IsVisible(2.6m)));
    }

    [Fact]
    public void AWrongAnswerFeedsNoCondition()
    {
        var procedure = Check(Number(1), Text(2) with { VisibleWhen = Compare(1, NumberComparison.Greater, 10) });

        var evaluation = Evaluate(procedure, new NumberAnswer(Id(1), 1000));

        Assert.Equal([Visible(1, isRequired: false, AnswerFault.OutsideLimits), Hidden(2)], evaluation.Fields.AsEnumerable());
    }

    [Fact]
    public void GroupsNeedAllOrAnyOfTheirConditions()
    {
        var procedure = Check(
            YesNo(1),
            YesNo(2),
            Text(3) with { VisibleWhen = All(Is(1, true), Is(2, true)) },
            Text(4) with { VisibleWhen = Any(Is(1, true), Is(2, true)) });

        var evaluation = Evaluate(procedure, new BooleanAnswer(Id(1), true));

        Assert.Equal([Hidden(3), Visible(4, isRequired: false)], evaluation.Fields.Skip(2));
    }

    [Fact]
    public void AnAnswerHasToFitItsField()
    {
        AssertFault(AnswerFault.WrongType, Text(1), new BooleanAnswer(Id(1), true));
        AssertFault(AnswerFault.WrongType, Picture(1), new TextAnswer(Id(1), "Seen"));
        AssertFault(AnswerFault.TooLong, Text(1), new TextAnswer(Id(1), new string('a', ProcedureLimits.LongestTextAnswer + 1)));
        AssertFault(AnswerFault.TooPrecise, Score(1), new NumberAnswer(Id(1), 2.5m));
        AssertFault(AnswerFault.OutsideLimits, Score(1), new NumberAnswer(Id(1), 6));
        AssertFault(AnswerFault.UnknownOption, Single(1), new ChoiceAnswer(Id(1), [Id(77)]));
        AssertFault(AnswerFault.TooManyOptions, Single(1), new ChoiceAnswer(Id(1), [FirstOption, SecondOption]));
        AssertFault(AnswerFault.TooManyOptions, Multiple(1), new ChoiceAnswer(Id(1), [FirstOption, FirstOption]));
        AssertFault(null, Multiple(1), new ChoiceAnswer(Id(1), [FirstOption, SecondOption]));
        AssertFault(null, Photo(1), new FileAnswer(Id(1), Id(5), "image/png", 1000));
        AssertFault(AnswerFault.WrongFileSize, Photo(1), new FileAnswer(Id(1), Id(5), "image/png", 1001));
        AssertFault(AnswerFault.WrongContentType, Photo(1), new FileAnswer(Id(1), Id(5), "application/pdf", 10));
        var place = new PlaceField { Id = Id(1), Phase = ProcedurePhase.Work, Label = "Position" };
        AssertFault(null, place, new PlaceAnswer(Id(1), -90, 180));
        AssertFault(AnswerFault.OutsideLimits, place, new PlaceAnswer(Id(1), 90.1m, 0));
    }

    [Fact]
    public void AFieldTakesOneAnswerAndAnUnknownFieldNone()
    {
        var evaluation = Evaluate(
            Check(Text(1)), new TextAnswer(Id(1), "a"), new TextAnswer(Id(1), "b"), new TextAnswer(Id(9), "c"));

        Assert.Equal([Visible(1, isRequired: false, AnswerFault.Repeated)], evaluation.Fields.AsEnumerable());
        Assert.Equal([Id(9)], evaluation.UnknownFieldIds.AsEnumerable());
    }

    [Fact]
    public void EachPartOfTheWorkHasItsOwnFaults()
    {
        var procedure = Check(
            Text(1) with { Phase = ProcedurePhase.Start, IsRequired = true },
            Text(2) with { IsRequired = true },
            Text(3) with { Phase = ProcedurePhase.HandOver, IsRequired = true });

        var evaluation = Evaluate(procedure, new TextAnswer(Id(1), "Done"));

        Assert.Empty(evaluation.FaultsIn(ProcedurePhase.Start));
        Assert.Equal([Id(2)], evaluation.FaultsIn(ProcedurePhase.Work).Select(field => field.FieldId));
        Assert.Equal([Id(3)], evaluation.FaultsIn(ProcedurePhase.HandOver).Select(field => field.FieldId));
    }

    private static ProcedureEvaluation Evaluate(CheckedProcedure procedure, params ProcedureAnswer[] answers) =>
        ProcedureEvaluator.Evaluate(procedure, answers);

    private static void AssertFault(AnswerFault? expected, ProcedureField field, ProcedureAnswer answer) =>
        Assert.Equal(expected, Assert.Single(Evaluate(Check(field), answer).Fields).Fault);

    private static FieldState Visible(int id, bool isRequired, AnswerFault? fault = null) =>
        new(Id(id), ProcedurePhase.Work, IsVisible: true, isRequired, fault);

    private static FieldState Hidden(int id) =>
        new(Id(id), ProcedurePhase.Work, IsVisible: false, IsRequired: false, Fault: null);
}
