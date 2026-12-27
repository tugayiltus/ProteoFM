using System.Globalization;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.UnitTests;

/// <summary>What the ready forms ask after an answer. The labels are the English ones.</summary>
public sealed class ReadyFormAnswerTests
{
    private const string Defect = "What is not in order?";
    private const string OutOfUse = "Is the truck out of use and the key removed?";
    private const string LiftStopped = "Did you take the lift out of use?";
    private const string Secured = "Is the pump switched off and secured against switching on?";
    private const string UnitSecured = "Is the unit switched off and secured against switching on?";
    private const string UnitRunsAgain = "Does the unit run again after the service?";
    private const string PumpRunsAgain = "Does the pump run again after the service?";
    private const string Entered = "Does somebody enter the pit?";
    private const string Air = "Was the air in the pit measured before entering?";
    private const string WhyNot = "Why not?";
    private const string ShortText = "Text";
    private const string Yes = "yes";
    private const string No = "no";
    private const string Failed = "Not in order";

    private static readonly ProcedureGallery Gallery = ProcedureGallery.Load();

    /// <summary>The questions whose good answer is not "yes".</summary>
    private static readonly string[] GoodWhenNo = ["Is this date in the past?"];

    private static readonly string[] MovingChecks =
    [
        "Does the truck start?", "Brake and parking brake", "Steering", "Mast lifts, lowers and tilts evenly",
        "Horn, lights and warning signals",
    ];

    private static readonly string[] RunningGenerator =
    [
        "Did it start at the first attempt?", "Output voltage between two phases", "Frequency", "Length of the run",
        "No leaks, no unusual noise",
    ];

    private static readonly string[] WorkOnTheUnit =
    [
        "Was the filter changed?", "Belt and bearings", "Drain pan clean, water runs off", "Dampers move freely",
        UnitRunsAgain, "Supply air temperature after the start",
    ];

    private static readonly string[] WorkOnThePump =
    [
        "Impeller free of rags and wear", "Cable and lifting chain", "Oil chamber without water", PumpRunsAgain,
        "Level switch starts and stops the pump", "Current while pumping",
    ];

    /// <summary>
    /// The answers that say that the machine does not run, and what nobody can answer then. A form without a machine that runs
    /// has an empty entry, so that a new form cannot be forgotten.
    /// </summary>
    private static readonly Dictionary<string, Standstill> Standstills = new()
    {
        ["fire-extinguisher-check"] = new([], []),
        ["emergency-light-test"] = new(
            [("Does the light come on when the mains power is off?", No)],
            ["How long did it stay on during the test?", "Even light, cover clean"]),
        ["air-handling-unit-service"] = new(
            [("Does the unit run when it is switched on?", No), (UnitRunsAgain, No)],
            ["Pressure loss over the filter before the service", "Supply air temperature after the start"]),
        ["generator-test-run"] = new(
            [("Did the generator start and run?", No)], [.. RunningGenerator, "Reading of the hour meter"]),
        ["lift-visual-check"] = new(
            [("Does the lift run?", No)],
            [
                "Doors open and close without a jerk", "Doors open again when something is in the way",
                "Step between the car and the floor", "Light, buttons and displays", "What do you notice during the ride?",
                "Did somebody answer the emergency call?",
            ]),
        ["cleaning-inspection"] = new([], []),
        ["cold-chain-check"] = new([("Could you measure the temperature?", No)], ["Measured temperature"]),
        ["cold-room-temperature"] = new(
            [("Does the display show a temperature?", No)], ["Temperature on the display"]),
        ["forklift-daily-check"] = new(
            [(MovingChecks[0], No)], [.. MovingChecks[1..], "Reading of the hour meter"]),
        ["heating-pump-service"] = new(
            [("Does the pump run when it is switched on?", No)],
            ["Flow temperature", "Return temperature", "Quiet run without air"]),
        ["waste-water-pump-service"] = new([(PumpRunsAgain, No)], [.. WorkOnThePump[^2..]]),
        ["electrical-panel-visual-check"] = new([], []),
        ["room-handover"] = new([], []),
    };

    public static TheoryData<string> Codes => [.. Gallery.Forms.Select(form => form.Code)];

    /// <summary>Good answers ask for no defect, and nothing stays open. Not every form has all of these questions.</summary>
    [Theory]
    [MemberData(nameof(Codes))]
    public void GoodAnswersFinishTheForm(string code)
    {
        var result = Answer(code, []);

        Assert.True(result.CanBeFinished);
        Assert.All(
            new[] { Defect, OutOfUse, LiftStopped }.Where(result.Has), question => Assert.False(result.Asks(question)));
    }

    [Theory]
    [InlineData("forklift-daily-check", "Forks and chains without damage", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "Tyres and wheels", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "No leaks under the truck", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "Seat belt and protective roof", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "Does the truck start?", No, OutOfUse)]
    [InlineData("forklift-daily-check", "Brake and parking brake", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "Steering", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "Mast lifts, lowers and tilts evenly", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "Horn, lights and warning signals", Failed, OutOfUse)]
    [InlineData("waste-water-pump-service", Secured, No, null)]
    [InlineData("waste-water-pump-service", "Was the air in the pit measured before entering?", No, null)]
    [InlineData("waste-water-pump-service", PumpRunsAgain, No, null)]
    [InlineData("generator-test-run", "Did the generator start and run?", No, null)]
    [InlineData("generator-test-run", "Did it start at the first attempt?", No, null)]
    [InlineData("generator-test-run", "Is the switch back in automatic mode?", No, null)]
    [InlineData("emergency-light-test", "Does the light come on when the mains power is off?", No, null)]
    [InlineData("emergency-light-test", "How long did it stay on during the test?", "59", null)]
    [InlineData("lift-visual-check", "Does the lift run?", No, LiftStopped)]
    [InlineData("lift-visual-check", "Doors open and close without a jerk", Failed, LiftStopped)]
    [InlineData("lift-visual-check", "Doors open again when something is in the way", Failed, LiftStopped)]
    [InlineData("lift-visual-check", "Step between the car and the floor", "11", LiftStopped)]
    [InlineData("lift-visual-check", "What do you notice during the ride?", "Shaking", LiftStopped)]
    [InlineData("lift-visual-check", "What do you notice during the ride?", "Smell", LiftStopped)]
    [InlineData("lift-visual-check", "Did somebody answer the emergency call?", No, LiftStopped)]
    [InlineData("air-handling-unit-service", UnitSecured, No, WhyNot)]
    [InlineData("air-handling-unit-service", "Does the unit run when it is switched on?", No, null)]
    [InlineData("air-handling-unit-service", UnitRunsAgain, No, null)]
    [InlineData("fire-extinguisher-check", "Is the extinguisher in its place?", No, null)]
    [InlineData("fire-extinguisher-check", "Can the date of the next service be read on the label?", No, null)]
    [InlineData("fire-extinguisher-check", "Is this date in the past?", Yes, null)]
    [InlineData("cold-room-temperature", "Does the display show a temperature?", No, null)]
    [InlineData("heating-pump-service", "Does the pump run when it is switched on?", No, null)]
    public void AnUnsafeAnswerHasAConsequence(string code, string question, string answer, string? alsoAsked)
    {
        var result = Answer(code, [(question, answer)]);

        Assert.True(result.Requires(Defect));
        Assert.True(result.CanBeFinished);
        if (alsoAsked is not null)
        {
            Assert.True(result.Requires(alsoAsked));
        }
    }

    [Fact]
    public void AFaultAtStandstillEndsTheWayToTheChecksInMotion()
    {
        string[] standing =
        [
            "Forks and chains without damage", "Tyres and wheels", "No leaks under the truck", "Seat belt and protective roof",
        ];

        Assert.All(standing, check => AssertHidden(Answer("forklift-daily-check", [(check, Failed)]), MovingChecks));
        Assert.All(MovingChecks, check => Assert.True(Answer("forklift-daily-check", []).Requires(check)));
    }

    [Fact]
    public void NobodyWorksOnAMachineThatIsNotSecured()
    {
        AssertHidden(Answer("air-handling-unit-service", [(UnitSecured, No)]), WorkOnTheUnit);
        AssertHidden(
            Answer("waste-water-pump-service", [(Secured, No)]), [.. WorkOnThePump, Entered]);
    }

    [Fact]
    public void TheAirIsMeasuredOnlyWhenSomebodyEntersThePit()
    {
        Assert.True(Answer("waste-water-pump-service", [(Entered, Yes)]).Requires(Air));
        AssertHidden(Answer("waste-water-pump-service", [(Entered, No)]), [Air, Defect]);
    }

    [Fact]
    public void ALabelThatCannotBeReadHasNoDate() => AssertHidden(
        Answer("fire-extinguisher-check", [("Can the date of the next service be read on the label?", No)]),
        ["Date of the next service on the label", "Is this date in the past?"]);

    [Fact]
    public void ALightThatIsNotChargingAgainNeedsAReason()
    {
        const string Restored = "Is the mains power back on and is the light charging?";

        AssertHidden(Answer("emergency-light-test", []), [WhyNot]);
        Assert.True(Answer("emergency-light-test", [(Restored, No)]).Requires(WhyNot));
    }

    /// <summary>Whoever leaves an unsafe machine in use, or tests without a word to the people, says why.</summary>
    [Theory]
    [InlineData("forklift-daily-check", "Tyres and wheels", Failed, OutOfUse)]
    [InlineData("forklift-daily-check", "Steering", Failed, OutOfUse)]
    [InlineData("lift-visual-check", "Does the lift run?", No, LiftStopped)]
    [InlineData("emergency-light-test", null, null, "Do the people in the area know about the test?")]
    public void APrecautionThatWasNotTakenNeedsAReason(string code, string? fault, string? answer, string precaution)
    {
        (string Question, string Answer)[] before = fault is null || answer is null ? [] : [(fault, answer)];

        AssertHidden(Answer(code, before), [WhyNot]);
        var result = Answer(code, [.. before, (precaution, No)]);
        Assert.True(result.Requires(WhyNot));
        Assert.True(result.CanBeFinished);
    }

    [Fact]
    public void NobodyChecksThePumpInAPitWithoutMeasuredAir()
    {
        var checks = WorkOnThePump[..3];

        AssertHidden(Answer("waste-water-pump-service", [(Entered, Yes), (Air, No)]), checks);
        Assert.All(checks, check => Assert.True(Answer("waste-water-pump-service", [(Entered, Yes), (Air, Yes)]).Requires(check)));
        Assert.All(checks, check => Assert.True(Answer("waste-water-pump-service", [(Entered, No)]).Requires(check)));
    }

    /// <summary>The evaluation compares no date with today, so the form has to say who does it.</summary>
    [Fact]
    public void ThePersonIsToldToCompareTheDate()
    {
        var question = Gallery.Get("fire-extinguisher-check").Texts["en"].Procedure.Definition.Sections
            .SelectMany(section => section.Fields).Single(field => field.Label == "Is this date in the past?");

        Assert.Equal("Compare the date with today yourself. The form cannot do it.", question.Instructions);
    }

    [Fact]
    public void EveryFormSaysWhatIsLeftWhenItsMachineDoesNotRun() =>
        Assert.Equal(Gallery.Forms.Select(form => form.Code).Order(), Standstills.Keys.Order());

    /// <summary>The answers that nobody can know are left out, and no form asks for them.</summary>
    [Theory]
    [MemberData(nameof(Codes))]
    public void AFormCanBeFinishedHonestlyWhenTheMachineDoesNotRun(string code)
    {
        var (answers, unknown) = Standstills[code];

        var result = Answer(code, answers, unknown);

        Assert.True(result.CanBeFinished);
        Assert.Equal(answers.Length > 0, result.Requires(Defect));
        Assert.All(unknown, question => Assert.False(result.Requires(question)));
    }

    private static void AssertHidden(Result result, string[] questions) =>
        Assert.All(questions, question => Assert.False(result.Asks(question)));

    /// <summary>Gives every question a good answer, except for those that are named.</summary>
    private static Result Answer(string code, (string Question, string Answer)[] given, string[]? unknown = null)
    {
        var procedure = Gallery.Get(code).Texts["en"].Procedure;
        var fields = procedure.Definition.Sections.SelectMany(section => section.Fields).ToList();
        var labels = fields.Select(field => field.Label).ToHashSet();
        Assert.All(given, one => Assert.Contains(one.Question, labels));
        Assert.All(unknown ?? [], question => Assert.Contains(question, labels));
        var chosen = given.ToDictionary(one => one.Question, one => one.Answer);
        var answers = fields.Where(field => unknown?.Contains(field.Label) != true)
            .Select(field => AnswerOf(field, chosen.GetValueOrDefault(field.Label))).ToList();
        return new Result(fields, ProcedureEvaluator.Evaluate(procedure, answers));
    }

    private static ProcedureAnswer AnswerOf(ProcedureField field, string? chosen) => field switch
    {
        YesNoField => new BooleanAnswer(field.Id, (chosen ?? (GoodWhenNo.Contains(field.Label) ? No : Yes)) == Yes),
        ChoiceField choice => new ChoiceAnswer(
            field.Id, [chosen is null ? choice.Options[0].Id : choice.Options.Single(option => option.Label == chosen).Id]),
        NumberField number => new NumberAnswer(field.Id, NumberOf(chosen, number.Expected, number.Minimum)),
        ScoreField score => new NumberAnswer(field.Id, NumberOf(chosen, score.Expected, score.Minimum)),
        DateField => new DateAnswer(field.Id, new DateOnly(2030, 1, 31)),
        TextField => new TextAnswer(field.Id, ShortText),
        MediaField media => new FileAnswer(field.Id, Guid.NewGuid(), media.ContentTypes[0], 1),
        _ => throw new NotSupportedException(field.GetType().Name),
    };

    private static decimal NumberOf(string? chosen, ExpectedRange? expected, decimal minimum) =>
        chosen is null ? expected?.Minimum ?? minimum : decimal.Parse(chosen, CultureInfo.InvariantCulture);

    private sealed record Standstill((string Question, string Answer)[] Answers, string[] Unknown);

    /// <summary>The forklift asks one question in two places, so a label can belong to two fields.</summary>
    private sealed class Result(List<ProcedureField> fields, ProcedureEvaluation evaluation)
    {
        public bool CanBeFinished => evaluation.Fields.All(state => state.Fault is null);

        public bool Has(string label) => fields.Any(field => field.Label == label);

        public bool Asks(string label) => StatesOf(label).Any(state => state.IsVisible);

        public bool Requires(string label) => StatesOf(label).Any(state => state.IsRequired);

        private List<FieldState> StatesOf(string label)
        {
            var ids = fields.Where(field => field.Label == label).Select(field => field.Id).ToHashSet();
            Assert.NotEmpty(ids);
            return [.. evaluation.Fields.Where(state => ids.Contains(state.FieldId))];
        }
    }
}
