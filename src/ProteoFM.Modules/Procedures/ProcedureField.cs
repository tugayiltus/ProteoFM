using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Procedures;

/// <summary>The part of the work in which a field is filled in. The values are in the order of the work.</summary>
public enum ProcedurePhase
{
    Start,
    Work,
    HandOver,
}

/// <summary>One question or instruction. The names of the types are part of the storage format.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextField), "text")]
[JsonDerivedType(typeof(NumberField), "number")]
[JsonDerivedType(typeof(CheckboxField), "checkbox")]
[JsonDerivedType(typeof(SingleChoiceField), "singleChoice")]
[JsonDerivedType(typeof(MultipleChoiceField), "multipleChoice")]
[JsonDerivedType(typeof(DateField), "date")]
[JsonDerivedType(typeof(PhotoField), "photo")]
[JsonDerivedType(typeof(SignatureField), "signature")]
[JsonDerivedType(typeof(YesNoField), "yesNo")]
[JsonDerivedType(typeof(PictureField), "picture")]
[JsonDerivedType(typeof(SoundField), "sound")]
[JsonDerivedType(typeof(PlaceField), "place")]
[JsonDerivedType(typeof(FileField), "file")]
[JsonDerivedType(typeof(ScoreField), "score")]
[JsonDerivedType(typeof(BarcodeField), "barcode")]
public abstract record ProcedureField
{
    private protected ProcedureField()
    {
    }

    /// <summary>Stays the same in all versions, whatever happens to the label and the place in the order.</summary>
    public required Guid Id { get; init; }

    /// <summary>The code of the item on the printed form.</summary>
    public string? ItemCode { get; init; }

    public required ProcedurePhase Phase { get; init; }

    public required string Label { get; init; }

    public string? Instructions { get; init; }

    /// <summary>Always required while visible.</summary>
    public bool IsRequired { get; init; }

    /// <summary>The field is hidden while this does not hold. Empty: always visible.</summary>
    public ProcedureCondition? VisibleWhen { get; init; }

    /// <summary>The field is also required while this holds.</summary>
    public ProcedureCondition? RequiredWhen { get; init; }
}

public sealed record TextField : ProcedureField;

public sealed record NumberField : ProcedureField
{
    public required string Unit { get; init; }

    /// <summary>The most digits after the point.</summary>
    public required int Precision { get; init; }

    public required decimal Minimum { get; init; }

    public required decimal Maximum { get; init; }

    /// <summary>Zeros at the end do not count: 1.50 fits one digit.</summary>
    internal bool FitsPrecision(decimal value) => decimal.Round(value, Precision) == value;
}

/// <summary>A clear "no" is an answer, so a required checkbox can stay unticked on purpose.</summary>
public sealed record CheckboxField : ProcedureField;

/// <summary>One answer of a choice.</summary>
/// <param name="Id">Unique in its field. Stays the same in all versions, whatever happens to the label.</param>
/// <param name="Label">What a person reads.</param>
public sealed record ChoiceOption(Guid Id, string Label);

public abstract record ChoiceField : ProcedureField
{
    private protected ChoiceField()
    {
    }

    public required ImmutableArray<ChoiceOption> Options { get; init; }
}

public sealed record SingleChoiceField : ChoiceField;

public sealed record MultipleChoiceField : ChoiceField;

public sealed record DateField : ProcedureField;

/// <summary>A field that is answered with one stored file.</summary>
public abstract record MediaField : ProcedureField
{
    private protected MediaField()
    {
    }

    /// <summary>The allowed kinds in small letters, such as `image/jpeg`.</summary>
    public required ImmutableArray<string> ContentTypes { get; init; }

    public required long LargestBytes { get; init; }
}

/// <summary>Evidence from the site. An instruction is a <see cref="PictureField"/>.</summary>
public sealed record PhotoField : MediaField;

/// <summary>The picture of a signature. It is no qualified electronic signature and is never shown as one.</summary>
public sealed record SignatureField : MediaField;

public sealed record YesNoField : ProcedureField;

/// <summary>A picture that explains the work. It takes no answer, so it is never evidence.</summary>
public sealed record PictureField : ProcedureField
{
    public required Guid FileId { get; init; }
}

public sealed record SoundField : MediaField;

/// <summary>The position on the earth at which the work is done.</summary>
public sealed record PlaceField : ProcedureField;

public sealed record FileField : MediaField;

/// <summary>Whole points between two limits.</summary>
public sealed record ScoreField : ProcedureField
{
    public required int Minimum { get; init; }

    public required int Maximum { get; init; }
}

public sealed record BarcodeField : ProcedureField;
