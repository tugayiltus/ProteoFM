using System.Collections.Immutable;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Identity;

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

    /// <summary>The member who is responsible for the step. Never together with <see cref="ResponsibleRole"/>.</summary>
    public Guid? ResponsibleId { get; init; }

    /// <summary>The role that is responsible for the step, whoever has it.</summary>
    public Role? ResponsibleRole { get; init; }

    /// <summary>A remark for the person who does the work.</summary>
    public string? Note { get; init; }

    /// <summary>A page that explains the step. Only https. The server never opens it.</summary>
    public string? WebAddress { get; init; }

    /// <summary>A PDF of the procedure that belongs to the step.</summary>
    public Guid? DocumentId { get; init; }

    /// <summary>A video of the procedure that shows the step.</summary>
    public Guid? VideoId { get; init; }

    /// <summary>The asset that the step is about.</summary>
    public Guid? AssetId { get; init; }

    /// <summary>
    /// `true` lets a person say with a reason that the question does not fit here. A position allows it without this mark, so
    /// that nobody has to tell where they are.
    /// </summary>
    public bool? MayBeNotApplicable { get; init; }

    /// <summary>
    /// How much the item counts for the score of an inspection. Only for items that <see cref="ItemJudge"/> can judge. Empty: it
    /// does not count.
    /// </summary>
    public int? Weight { get; init; }

    /// <summary>`true` makes a failure of the item a nonconformity, whatever the score is.</summary>
    public bool? IsCritical { get; init; }

    /// <summary>`true` asks for a photo as evidence when the item fails.</summary>
    public bool? NeedsPhotoOnFailure { get; init; }

    /// <summary>
    /// `true` asks the person to confirm that they looked at the document and the video of the step before they hand the
    /// inspection in. It never proves that somebody is qualified.
    /// </summary>
    public bool? MustReview { get; init; }
}

/// <summary>The normal values of a number or a score, both ends included. They lie inside the limits of the field.</summary>
public sealed record ExpectedRange(decimal Minimum, decimal Maximum);

public sealed record TextField : ProcedureField;

public sealed record NumberField : ProcedureField
{
    public required string Unit { get; init; }

    /// <summary>The most digits after the point.</summary>
    public required int Precision { get; init; }

    /// <summary>
    /// The lowest value that can be entered. Anything below is a mistake and is refused. A reading that is only unusual lies
    /// inside the limits and outside <see cref="Expected"/>.
    /// </summary>
    public required decimal Minimum { get; init; }

    /// <summary>The highest value that can be entered.</summary>
    public required decimal Maximum { get; init; }

    /// <summary>The normal range. An answer outside it is taken, and the evaluation says so. Empty: every value is normal.</summary>
    public ExpectedRange? Expected { get; init; }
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
    /// <summary>An image of the procedure.</summary>
    public required Guid FileId { get; init; }
}

public sealed record SoundField : MediaField;

/// <summary>The position on the earth at which the work is done.</summary>
public sealed record PlaceField : ProcedureField;

public sealed record FileField : MediaField;

/// <summary>Whole points between two limits.</summary>
public sealed record ScoreField : ProcedureField
{
    /// <summary>
    /// The lowest value that can be entered. Anything below is a mistake and is refused. A reading that is only unusual lies
    /// inside the limits and outside <see cref="Expected"/>.
    /// </summary>
    public required int Minimum { get; init; }

    /// <summary>The highest value that can be entered.</summary>
    public required int Maximum { get; init; }

    /// <summary>The normal range. An answer outside it is taken, and the evaluation says so. Empty: every value is normal.</summary>
    public ExpectedRange? Expected { get; init; }
}

public sealed record BarcodeField : ProcedureField;
