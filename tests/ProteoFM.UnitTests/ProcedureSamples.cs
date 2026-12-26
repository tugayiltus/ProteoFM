using System.Collections.Immutable;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.UnitTests;

/// <summary>Short ways to the parts of a procedure for the tests.</summary>
internal static class ProcedureSamples
{
    public static readonly Guid FirstOption = Id(901);
    public static readonly Guid SecondOption = Id(902);

    /// <summary>The same number always gives the same id, so a failed test names the field.</summary>
    public static Guid Id(int number) => new(number, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]);

    public static ProcedureDefinition Define(params ImmutableArray<ProcedureField> fields) =>
        new() { Sections = [new ProcedureSection { Id = Id(1000), Title = "Filter", Fields = fields }] };

    public static CheckedProcedure Check(params ImmutableArray<ProcedureField> fields)
    {
        Assert.True(CheckedProcedure.TryCreate(Define(fields), out var procedure, out var faults), string.Join(", ", faults));
        return procedure;
    }

    public static string Write(ProcedureDefinition definition)
    {
        Assert.True(ProcedureJson.TryWrite(definition, out var json, out var faults), string.Join(", ", faults));
        return json;
    }

    public static TextField Text(int id) => new() { Id = Id(id), Phase = ProcedurePhase.Work, Label = "Remarks" };

    public static CheckboxField Checkbox(int id) => new() { Id = Id(id), Phase = ProcedurePhase.Work, Label = "Is clean" };

    public static YesNoField YesNo(int id) => new() { Id = Id(id), Phase = ProcedurePhase.Work, Label = "Is the unit off?" };

    public static NumberField Number(int id) => new()
    {
        Id = Id(id),
        Phase = ProcedurePhase.Work,
        Label = "Pressure",
        Unit = "bar",
        Precision = 1,
        Minimum = -0.5m,
        Maximum = 12.5m,
    };

    public static ScoreField Score(int id) =>
        new() { Id = Id(id), Phase = ProcedurePhase.Work, Label = "Tidiness", Minimum = 1, Maximum = 5 };

    public static SingleChoiceField Single(int id) => new()
    {
        Id = Id(id),
        Phase = ProcedurePhase.Work,
        Label = "Colour",
        Options = [new ChoiceOption(FirstOption, "Grey"), new ChoiceOption(SecondOption, "Black")],
    };

    public static MultipleChoiceField Multiple(int id) => new()
    {
        Id = Id(id),
        Phase = ProcedurePhase.Work,
        Label = "Damage",
        Options = [new ChoiceOption(FirstOption, "Dent"), new ChoiceOption(SecondOption, "Rust")],
    };

    public static PhotoField Photo(int id) => new()
    {
        Id = Id(id),
        Phase = ProcedurePhase.Work,
        Label = "Photo of the filter",
        ContentTypes = ["image/jpeg", "image/png"],
        LargestBytes = 1000,
    };

    public static PictureField Picture(int id) =>
        new() { Id = Id(id), Phase = ProcedurePhase.Work, Label = "Where the filter is", FileId = Id(800) };

    public static AnsweredCondition Answered(int id) => new() { FieldId = Id(id) };

    public static BooleanCondition Is(int id, bool value) => new() { FieldId = Id(id), Value = value };

    public static OptionCondition Has(int id, Guid option) => new() { FieldId = Id(id), OptionId = option };

    public static NumberCondition Compare(int id, NumberComparison comparison, decimal value) =>
        new() { FieldId = Id(id), Comparison = comparison, Value = value };

    /// <summary>As many fields as allowed, each sound, and together longer than a definition can be.</summary>
    public static IEnumerable<ProcedureField> LongTexts() => Enumerable.Range(1, ProcedureLimits.MostFields).Select(
        number => Text(number) with { Instructions = new string('a', ProcedureLimits.LongestInstructions) });

    public static OutsideExpectedCondition Outside(int id) => new() { FieldId = Id(id) };

    public static AllCondition All(params ImmutableArray<ProcedureCondition> conditions) => new() { Conditions = conditions };

    public static AnyCondition Any(params ImmutableArray<ProcedureCondition> conditions) => new() { Conditions = conditions };

    /// <summary>Every type of field and condition, and every property at least once.</summary>
    public static ProcedureDefinition Everything() => Define(
        Text(1) with { ItemCode = "4.2-b", Instructions = "Şalteri kapatın.", Phase = ProcedurePhase.Start, IsRequired = true },
        Number(2) with { VisibleWhen = Answered(1), Expected = new ExpectedRange(1.5m, 8) },
        Checkbox(3) with { RequiredWhen = Compare(2, NumberComparison.GreaterOrEqual, 2.5m) },
        Single(4) with { VisibleWhen = Is(3, false) },
        Multiple(5) with { RequiredWhen = All(Has(4, SecondOption), Any(Answered(1), Is(3, true))) },
        new DateField { Id = Id(6), Phase = ProcedurePhase.Work, Label = "Next change" },
        Photo(7) with { RequiredWhen = Outside(2) },
        new SignatureField
        {
            Id = Id(8),
            Phase = ProcedurePhase.HandOver,
            Label = "Signature",
            ContentTypes = ["image/png"],
            LargestBytes = 1000,
        },
        YesNo(9),
        Picture(10),
        new SoundField
        {
            Id = Id(11),
            Phase = ProcedurePhase.Work,
            Label = "Noise of the fan",
            ContentTypes = ["audio/mpeg"],
            LargestBytes = 1000,
        },
        new PlaceField { Id = Id(12), Phase = ProcedurePhase.Work, Label = "Position" },
        new FileField
        {
            Id = Id(13),
            Phase = ProcedurePhase.Work,
            Label = "Report",
            ContentTypes = ["application/pdf"],
            LargestBytes = 1000,
        },
        Score(14) with { Expected = new ExpectedRange(3, 5) },
        new BarcodeField { Id = Id(15), Phase = ProcedurePhase.Work, Label = "Code on the filter" },
        Checkbox(16) with
        {
            ResponsibleId = Id(810),
            Note = "Two people.",
            WebAddress = "https://example.test/manual",
            DocumentId = Id(801),
            VideoId = Id(802),
            AssetId = Id(820),
        },
        Checkbox(17) with { ResponsibleRole = Role.FacilityAdmin });
}
