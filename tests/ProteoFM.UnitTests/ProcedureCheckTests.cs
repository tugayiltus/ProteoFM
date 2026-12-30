using ProteoFM.Modules.Identity;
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
    public void APictureThatExplainsTheWorkHasNoAnswerToLeaveOut()
    {
        Assert.Equal([ProcedureFaultKind.MisplacedMark], Kinds(Picture(1) with { MayBeNotApplicable = true }));
        Assert.Empty(Kinds(Photo(1) with { MayBeNotApplicable = true }));
    }

    [Fact]
    public void OnlyAStepWithADocumentOrAVideoAsksToLookAtIt()
    {
        Assert.Equal([ProcedureFaultKind.MisplacedMark], Kinds(YesNo(1) with { MustReview = true }));
        Assert.Empty(Kinds(YesNo(1) with { MustReview = true, DocumentId = Guid.NewGuid() }));
        Assert.Empty(Kinds(Picture(1) with { MustReview = true, VideoId = Guid.NewGuid() }));
    }

    [Fact]
    public void OnlyItemsThatCanFailAreJudged()
    {
        Assert.Empty(Kinds(YesNo(1) with { Weight = 100, IsCritical = true, NeedsPhotoOnFailure = true }));
        Assert.Empty(Kinds(Score(1) with { Weight = 1 }));
        Assert.Equal([ProcedureFaultKind.MisplacedMark], Kinds(Score(1) with { IsCritical = true }));
        Assert.Equal([ProcedureFaultKind.MisplacedMark], Kinds(Number(1) with { Weight = 1 }));
        Assert.Equal([ProcedureFaultKind.MisplacedMark], Kinds(Single(1) with { NeedsPhotoOnFailure = true }));
        Assert.Equal([ProcedureFaultKind.WrongWeight], Kinds(YesNo(1) with { Weight = 0 }));
        Assert.Equal([ProcedureFaultKind.WrongWeight], Kinds(YesNo(1) with { Weight = 101 }));
    }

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

        var sections = Enumerable.Range(1, ProcedureLimits.MostSections + 1).Select(
            number => new ProcedureSection { Id = Id(number), Title = "Filter", Fields = [Text(number)] });
        Assert.Equal(
            [new ProcedureFault(ProcedureFaultKind.TooManySections)],
            Faults(new ProcedureDefinition { Sections = [.. sections] }));

        var longest = new string('a', ProcedureLimits.LongestInstructions);
        Assert.Equal([ProcedureFaultKind.TextTooLong], Kinds(Text(1) with { Instructions = longest + "a" }));

        var options = Enumerable.Range(1, ProcedureLimits.MostOptions + 1).Select(number => new ChoiceOption(Id(number), "Grey"));
        Assert.Equal([ProcedureFaultKind.TooManyOptions], Kinds(Single(1) with { Options = [.. options] }));
    }

    /// <summary>The single options of such a field are not looked at, so the work does not grow with their number.</summary>
    [Fact]
    public void TooManyOptionsAreOneFaultWhateverIsInThem()
    {
        var nameless = Enumerable.Repeat(new ChoiceOption(Guid.Empty, ""), ProcedureLimits.MostOptions + 1);

        Assert.Equal([ProcedureFaultKind.TooManyOptions], Kinds(Single(1) with { Options = [.. nameless] }));
    }

    [Fact]
    public void AConditionAsksOnlyForOptionsOfItsField() => Assert.Equal(
        [new ProcedureFault(ProcedureFaultKind.ConditionOnUnknownOption, Id(3))],
        Faults(Define(
            Single(1),
            Text(2) with { VisibleWhen = All(Has(1, FirstOption), Has(1, SecondOption)) },
            Text(3) with { VisibleWhen = All(Has(1, FirstOption), Has(1, Id(7))) })));

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("4.2-b", "3.1", null)]
    [InlineData("", "", null)]
    [InlineData("a\0b", null, ProcedureFaultKind.ForbiddenCharacter)]
    [InlineData(null, "a\0b", ProcedureFaultKind.ForbiddenCharacter)]
    [InlineData("<long>", null, ProcedureFaultKind.TextTooLong)]
    [InlineData(null, "<long>", ProcedureFaultKind.TextTooLong)]
    public void ASectionCanHaveACodeAndANumber(string? code, string? number, ProcedureFaultKind? kind)
    {
        var plain = Define(Text(1));
        var section = plain.Sections[0] with { Code = Lengthen(code), Number = Lengthen(number) };

        Assert.Equal(
            kind is { } found ? [new ProcedureFault(found, SectionId: section.Id)] : [],
            Faults(plain with { Sections = [section] }));

        static string? Lengthen(string? text) =>
            text == "<long>" ? new string('a', ProcedureLimits.LongestItemCode + 1) : text;
    }

    [Theory]
    [InlineData("https://example.test")]
    [InlineData("HTTPS://example.test:8443/manual/4?page=2#filter")]
    [InlineData("https://example.test/%C5%9Fema")]
    [InlineData("https://xn--ema-1va.test/a?b=c@d#e")]
    public void AStepCanNameAPageWithHttps(string address) => Assert.Empty(Kinds(Text(1) with { WebAddress = address }));

    [Theory]
    [InlineData("")]
    [InlineData("example.test")]
    [InlineData("/manual")]
    [InlineData("//example.test")]
    [InlineData("http://example.test")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,hello")]
    [InlineData("https:example.test")]
    [InlineData("https://")]
    [InlineData("https:///manual")]
    [InlineData("https://person@example.test")]
    [InlineData("https://:word@example.test")]
    [InlineData("https://example.test\\@other.test")]
    [InlineData(" https://example.test")]
    [InlineData("https://example.test/a b")]
    [InlineData("https://example.test/a\nb")]
    [InlineData("https://example.test/\u202Efdp.exe")]
    [InlineData("https://@example.test/")]
    [InlineData("https://example.test\u2044login.other.test/")]
    [InlineData("https://ex\u0430mple.test/")]
    [InlineData("https://example.test/\u3164")]
    [InlineData("https://example.test/\U000E0041")]
    [InlineData("https://example.test/şema")]
    public void AnyOtherAddressIsRefused(string address) =>
        Assert.Equal([ProcedureFaultKind.WrongAddress], Kinds(Text(1) with { WebAddress = address }));

    [Fact]
    public void TheContentsOfAStepAreChecked()
    {
        var note = new string('a', ProcedureLimits.LongestNote);
        var address = "https://example.test/" + new string('a', ProcedureLimits.LongestAddress);

        Assert.Empty(Kinds(Text(1) with { Note = note }));
        Assert.Equal([ProcedureFaultKind.TextTooLong], Kinds(Text(1) with { Note = note + "a" }));
        Assert.Equal([ProcedureFaultKind.ForbiddenCharacter], Kinds(Text(1) with { Note = "a\0b" }));
        Assert.Equal([ProcedureFaultKind.TextTooLong], Kinds(Text(1) with { WebAddress = address }));
        Assert.Equal([ProcedureFaultKind.UnknownRole], Kinds(Text(1) with { ResponsibleRole = (Role)99 }));
        Assert.Equal(
            [ProcedureFaultKind.TwoResponsible],
            Kinds(Text(1) with { ResponsibleId = Id(5), ResponsibleRole = Role.Technician }));
        Assert.All(
            new ProcedureField[]
            {
                Text(1) with { ResponsibleId = Guid.Empty },
                Text(1) with { DocumentId = Guid.Empty },
                Text(1) with { VideoId = Guid.Empty },
                Text(1) with { AssetId = Guid.Empty },
            },
            field => Assert.Equal([ProcedureFaultKind.NoId], Kinds(field)));
    }

    [Fact]
    public void AnUnknownPhaseOrComparisonIsNamed()
    {
        var phase = Text(1) with { Phase = (ProcedurePhase)7 };
        var comparison = Text(2) with { VisibleWhen = Compare(1, (NumberComparison)7, 1) };

        Assert.Equal([ProcedureFaultKind.UnknownPhase], Kinds(phase));
        Assert.Equal([ProcedureFaultKind.UnknownComparison], Kinds(Number(1), comparison));
    }

    [Fact]
    public void AListWithAGapIsAFault()
    {
        ProcedureCondition[] conditions = [Answered(1), null!];

        Assert.Contains(ProcedureFaultKind.NoValue, Kinds(Text(1), null!));
        Assert.Equal(
            [ProcedureFaultKind.NoValue], Kinds(Text(1), Text(2) with { VisibleWhen = All([.. conditions]) }));
        Assert.Equal([ProcedureFaultKind.NoValue], Kinds(Single(1) with { Options = [new(FirstOption, "Grey"), null!] }));
        Assert.Equal([ProcedureFaultKind.NoValue], Kinds(Photo(1) with { ContentTypes = ["image/png", null!] }));
        Assert.Contains(
            new ProcedureFault(ProcedureFaultKind.NoValue), Faults(new ProcedureDefinition { Sections = [null!] }));
    }

    [Fact]
    public void AListThatWasNeverSetIsAFault()
    {
        var section = new ProcedureSection { Id = Id(1000), Title = "Filter", Fields = default };

        Assert.Contains(ProcedureFaultKind.NoValue, Kinds(Single(1) with { Options = default }));
        Assert.Contains(ProcedureFaultKind.NoValue, Kinds(Photo(1) with { ContentTypes = default }));
        Assert.Contains(
            ProcedureFaultKind.NoValue, Kinds(Text(1) with { VisibleWhen = new AllCondition { Conditions = default } }));
        Assert.Contains(
            new ProcedureFault(ProcedureFaultKind.NoValue, SectionId: Id(1000)),
            Faults(new ProcedureDefinition { Sections = [section] }));
        Assert.Contains(
            new ProcedureFault(ProcedureFaultKind.NoValue), Faults(new ProcedureDefinition { Sections = default }));
    }

    [Fact]
    public void ATextThatIsNotThereIsAFault()
    {
        var section = new ProcedureSection { Id = Id(1000), Title = null!, Fields = [Text(1)] };

        Assert.Equal([ProcedureFaultKind.NoValue], Kinds(Text(1) with { Label = null! }));
        Assert.Equal([ProcedureFaultKind.NoValue], Kinds(Number(1) with { Unit = null! }));
        Assert.Equal([ProcedureFaultKind.NoValue], Kinds(Single(1) with { Options = [new(FirstOption, null!)] }));
        Assert.Equal(
            [new ProcedureFault(ProcedureFaultKind.NoValue, SectionId: Id(1000))],
            Faults(new ProcedureDefinition { Sections = [section] }));
    }

    [Fact]
    public void NoTextHoldsACharacterThatTheDatabaseRefuses()
    {
        const string Text = "a\0b";
        var section = new ProcedureSection { Id = Id(1000), Title = Text, Fields = [Checkbox(1)] };

        Assert.All(
            new ProcedureField[]
            {
                Checkbox(1) with { Label = Text },
                Checkbox(1) with { ItemCode = Text },
                Checkbox(1) with { Instructions = Text },
                Number(1) with { Unit = Text },
                Single(1) with { Options = [new(FirstOption, Text)] },
            },
            field => Assert.Equal([ProcedureFaultKind.ForbiddenCharacter], Kinds(field)));
        Assert.Equal([ProcedureFaultKind.WrongContentTypes], Kinds(Photo(1) with { ContentTypes = ["image/" + Text] }));
        Assert.Equal(
            [new ProcedureFault(ProcedureFaultKind.ForbiddenCharacter, SectionId: Id(1000))],
            Faults(new ProcedureDefinition { Sections = [section] }));
    }

    /// <summary>The pressure goes from -0.5 to 12.5 with one digit.</summary>
    [Theory]
    [InlineData(NumberComparison.Equal, "12.5", true)]
    [InlineData(NumberComparison.Equal, "12.6", false)]
    [InlineData(NumberComparison.Equal, "-0.6", false)]
    [InlineData(NumberComparison.Equal, "2.55", false)]
    [InlineData(NumberComparison.Less, "-0.4", true)]
    [InlineData(NumberComparison.Less, "-0.5", false)]
    [InlineData(NumberComparison.LessOrEqual, "-0.5", true)]
    [InlineData(NumberComparison.LessOrEqual, "-0.6", false)]
    [InlineData(NumberComparison.Greater, "12.4", true)]
    [InlineData(NumberComparison.Greater, "12.5", false)]
    [InlineData(NumberComparison.Greater, "2.55", true)]
    [InlineData(NumberComparison.GreaterOrEqual, "12.5", true)]
    [InlineData(NumberComparison.GreaterOrEqual, "12.6", false)]
    public void AComparisonNeedsAnAnswerThatCanFulfilIt(NumberComparison comparison, string value, bool canHold)
    {
        var limit = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(
            canHold ? [] : [ProcedureFaultKind.ConditionNeverHolds],
            Kinds(Number(1), Text(2) with { VisibleWhen = Compare(1, comparison, limit) }));
    }

    [Fact]
    public void AScoreIsNeverBetweenTwoPoints() => Assert.Equal(
        [ProcedureFaultKind.ConditionNeverHolds],
        Kinds(Score(1), Text(2) with { VisibleWhen = Compare(1, NumberComparison.Equal, 2.5m) }));

    [Fact]
    public void NothingLiesOutsideARangeThatIsMissingOrAsWideAsTheLimits()
    {
        var dependent = Text(2) with { VisibleWhen = Outside(1) };

        Assert.Empty(Kinds(Number(1) with { Expected = new ExpectedRange(-0.5m, 12.4m) }, dependent));
        Assert.Equal([ProcedureFaultKind.ConditionNeverHolds], Kinds(Number(1), dependent));
        Assert.Equal(
            [ProcedureFaultKind.ConditionNeverHolds],
            Kinds(Number(1) with { Expected = new ExpectedRange(-0.5m, 12.5m) }, dependent));
        Assert.Equal([ProcedureFaultKind.ConditionDoesNotFit], Kinds(Checkbox(1), dependent));
    }

    [Fact]
    public void TheExpectedRangeLiesInsideTheLimits()
    {
        Assert.All(
            new ProcedureField[]
            {
                Number(1) with { Expected = new ExpectedRange(-0.6m, 8) },
                Number(1) with { Expected = new ExpectedRange(1, 12.6m) },
                Number(1) with { Expected = new ExpectedRange(8, 1) },
                Number(1) with { Expected = new ExpectedRange(1.55m, 8) },
                Score(1) with { Expected = new ExpectedRange(0, 5) },
                Score(1) with { Expected = new ExpectedRange(1, 4.5m) },
            },
            field => Assert.Equal([ProcedureFaultKind.WrongExpectedRange], Kinds(field)));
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
