using ProteoFM.Modules.Procedures;
using static ProteoFM.UnitTests.ProcedureSamples;

namespace ProteoFM.UnitTests;

public sealed class ProcedureCheckTests
{
    [Fact]
    public void ADefinitionWithEveryTypeHasNoFault() => Assert.Empty(Faults(Everything()));

    [Fact]
    public void AFaultyDefinitionGivesNoCheckedProcedure()
    {
        Assert.False(CheckedProcedure.TryCreate(Define(Text(1) with { Label = " " }), out var procedure, out var faults));
        Assert.Null(procedure);
        Assert.Equal([new ProcedureFault(ProcedureFaultKind.NoText, Id(1))], faults.AsEnumerable());
    }

    [Fact]
    public void EveryFaultIsNamedWithItsField()
    {
        var faults = Faults(Define(
            Text(1) with { Label = "" },
            Number(2) with { Precision = 7, Unit = " " },
            Text(2),
            Single(3) with { Options = [] },
            Text(4) with { VisibleWhen = Answered(99) }));

        Assert.Equal(
            [
                new ProcedureFault(ProcedureFaultKind.NoText, Id(1)),
                new ProcedureFault(ProcedureFaultKind.NoText, Id(2)),
                new ProcedureFault(ProcedureFaultKind.WrongPrecision, Id(2)),
                new ProcedureFault(ProcedureFaultKind.RepeatedId, Id(2)),
                new ProcedureFault(ProcedureFaultKind.NoOptions, Id(3)),
                new ProcedureFault(ProcedureFaultKind.ConditionOnUnknownField, Id(4)),
            ],
            faults);
    }

    [Fact]
    public void ALoopOverSeveralFieldsIsFoundInEachOfThem()
    {
        var faults = Faults(Define(
            Text(1) with { VisibleWhen = Answered(3) },
            Text(2) with { VisibleWhen = Answered(1) },
            Text(3) with { RequiredWhen = Answered(2) },
            Text(4) with { VisibleWhen = Answered(3) }));

        Assert.Equal(
            [
                new ProcedureFault(ProcedureFaultKind.ConditionOnLaterField, Id(1)),
                new ProcedureFault(ProcedureFaultKind.ConditionLoop, Id(1)),
                new ProcedureFault(ProcedureFaultKind.ConditionLoop, Id(2)),
                new ProcedureFault(ProcedureFaultKind.ConditionLoop, Id(3)),
            ],
            faults);
    }

    [Fact]
    public void AFieldCannotDependOnItself() => Assert.Equal(
        [ProcedureFaultKind.ConditionOnLaterField, ProcedureFaultKind.ConditionLoop],
        Kinds(Text(1) with { VisibleWhen = Answered(1) }));

    [Fact]
    public void AnOptionCannotBeRemovedWhileAConditionUsesIt()
    {
        var choice = Single(1);
        var dependent = Text(2) with { VisibleWhen = Any(Has(1, FirstOption), Has(1, SecondOption)) };

        Assert.Empty(Kinds(choice, dependent));
        Assert.Equal(
            [new ProcedureFault(ProcedureFaultKind.ConditionOnUnknownOption, Id(2))],
            Faults(Define(choice with { Options = [choice.Options[0]] }, dependent)));
    }

    [Fact]
    public void AConditionCannotWaitForALaterPartOfTheWork() => Assert.Equal(
        [ProcedureFaultKind.ConditionOnLaterPhase],
        Kinds(
            Text(1) with { Phase = ProcedurePhase.HandOver },
            Text(2) with { Phase = ProcedurePhase.Start, VisibleWhen = Answered(1) }));

    [Fact]
    public void AComparisonHasToFitTheTypeOfTheField()
    {
        Assert.Equal([ProcedureFaultKind.ConditionDoesNotFit], Kinds(Number(1), Text(2) with { VisibleWhen = Is(1, true) }));
        Assert.Equal(
            [ProcedureFaultKind.ConditionDoesNotFit], Kinds(Text(1), Text(2) with { VisibleWhen = Has(1, FirstOption) }));
        Assert.Equal(
            [ProcedureFaultKind.ConditionDoesNotFit],
            Kinds(Checkbox(1), Text(2) with { VisibleWhen = Compare(1, NumberComparison.Equal, 1) }));
        Assert.Equal([ProcedureFaultKind.ConditionDoesNotFit], Kinds(Picture(1), Text(2) with { VisibleWhen = Answered(1) }));
    }

    [Fact]
    public void ConditionsHaveALimitedDepthAndSize()
    {
        Assert.Empty(Kinds(Text(1), Text(2) with { VisibleWhen = Nest(ProcedureLimits.DeepestCondition - 1) }));
        Assert.Equal(
            [ProcedureFaultKind.ConditionTooDeep],
            Kinds(Text(1), Text(2) with { VisibleWhen = Nest(ProcedureLimits.DeepestCondition) }));
        Assert.Equal(
            [ProcedureFaultKind.ConditionTooLarge],
            Kinds(Text(1), Text(2) with
            {
                VisibleWhen = All([.. Enumerable.Repeat<ProcedureCondition>(Answered(1), ProcedureLimits.MostConditionParts)]),
            }));
        Assert.Equal([ProcedureFaultKind.EmptyCondition], Kinds(Text(1) with { VisibleWhen = All() }));
    }

    [Theory]
    [InlineData("0.5", "0.5", 1, null)]
    [InlineData("0.50", "1.00", 1, null)]
    [InlineData("2", "1", 1, ProcedureFaultKind.WrongLimits)]
    [InlineData("0.55", "1", 1, ProcedureFaultKind.WrongLimits)]
    [InlineData("0", "1", -1, ProcedureFaultKind.WrongPrecision)]
    public void ANumberNeedsSoundLimits(string minimum, string maximum, int precision, ProcedureFaultKind? kind)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        var number = Number(1) with
        {
            Minimum = decimal.Parse(minimum, invariant),
            Maximum = decimal.Parse(maximum, invariant),
            Precision = precision,
        };

        Assert.Equal(kind is null ? [] : [kind.Value], Kinds(number));
    }

    [Fact]
    public void AScoreNeedsTwoDifferentLimits() =>
        Assert.Equal([ProcedureFaultKind.WrongLimits], Kinds(Score(1) with { Minimum = 5 }));

    [Fact]
    public void AMediaFieldNamesKindsThatFitAndASizeThatTheStorageTakes()
    {
        Assert.Equal([ProcedureFaultKind.NoContentTypes], Kinds(Photo(1) with { ContentTypes = [] }));
        Assert.Equal([ProcedureFaultKind.WrongContentTypes], Kinds(Photo(1) with { ContentTypes = ["audio/mpeg"] }));
        Assert.Equal([ProcedureFaultKind.WrongContentTypes], Kinds(Photo(1) with { ContentTypes = ["image/*"] }));
        Assert.Equal([ProcedureFaultKind.WrongFileSize], Kinds(Photo(1) with { LargestBytes = 0 }));
        Assert.Equal(
            [ProcedureFaultKind.WrongFileSize], Kinds(Photo(1) with { LargestBytes = ProcedureLimits.LargestFile + 1 }));
    }

    [Fact]
    public void APictureThatExplainsTheWorkCannotBeRequired() =>
        Assert.Equal([ProcedureFaultKind.RequiredInstruction], Kinds(Picture(1) with { IsRequired = true }));

    [Fact]
    public void OptionsHaveTheirOwnIds() => Assert.Equal(
        [ProcedureFaultKind.RepeatedId, ProcedureFaultKind.NoId],
        Kinds(Single(1) with
        {
            Options = [new(FirstOption, "Grey"), new(FirstOption, "Black"), new(Guid.Empty, "White")],
        }));

    [Fact]
    public void SectionsAreCheckedToo()
    {
        var section = new ProcedureSection { Id = Id(1000), Title = "", Fields = [Text(1)] };
        var definition = new ProcedureDefinition { Sections = [section, section with { Title = "Fan", Fields = [Text(2)] }] };

        Assert.Equal(
            [
                new ProcedureFault(ProcedureFaultKind.NoText, SectionId: Id(1000)),
                new ProcedureFault(ProcedureFaultKind.RepeatedId, SectionId: Id(1000)),
            ],
            Faults(definition));
    }

    [Fact]
    public void TheSizeOfAProcedureIsLimited()
    {
        Assert.Equal([ProcedureFaultKind.NoFields], Kinds());
        Assert.Empty(Kinds(Texts(ProcedureLimits.MostFields)));
        Assert.Equal([ProcedureFaultKind.TooManyFields], Kinds(Texts(ProcedureLimits.MostFields + 1)));

        var longest = new string('a', ProcedureLimits.LongestInstructions);
        Assert.Equal([ProcedureFaultKind.TextTooLong], Kinds(Text(1) with { Instructions = longest + "a" }));
        Assert.Equal(
            [ProcedureFaultKind.TooLarge],
            Kinds([.. Texts(ProcedureLimits.MostFields).Select(field => field with { Instructions = longest })]));

        var options = Enumerable.Range(1, ProcedureLimits.MostOptions + 1).Select(number => new ChoiceOption(Id(number), "Grey"));
        Assert.Equal([ProcedureFaultKind.TooManyOptions], Kinds(Single(1) with { Options = [.. options] }));
    }

    [Fact]
    public void PassedAndFailedIsAnOrdinaryChoice()
    {
        var field = PassFail.Create(Id(1), ProcedurePhase.Work, "Filter", "Passed", "Failed");

        Assert.Empty(Kinds(field, Photo(2) with { RequiredWhen = Has(1, PassFail.FailedId) }));
    }

    private static ProcedureField[] Texts(int count) => [.. Enumerable.Range(1, count).Select(Text)];

    private static ProcedureCondition Nest(int groups) =>
        Enumerable.Range(0, groups).Aggregate((ProcedureCondition)Answered(1), (inner, _) => All(inner));

    private static IEnumerable<ProcedureFaultKind> Kinds(params ProcedureField[] fields) =>
        Faults(Define([.. fields])).Select(fault => fault.Kind);

    /// <summary>As an array, so that a test compares the items.</summary>
    private static ProcedureFault[] Faults(ProcedureDefinition definition) => [.. ProcedureCheck.FindFaults(definition)];
}
