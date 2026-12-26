using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Procedures;

/// <summary>What a person entered in one field. Without an answer there is none of these, or one with nothing in it.</summary>
/// <param name="FieldId">The field.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextAnswer), "text")]
[JsonDerivedType(typeof(NumberAnswer), "number")]
[JsonDerivedType(typeof(BooleanAnswer), "boolean")]
[JsonDerivedType(typeof(ChoiceAnswer), "choice")]
[JsonDerivedType(typeof(DateAnswer), "date")]
[JsonDerivedType(typeof(PlaceAnswer), "place")]
[JsonDerivedType(typeof(FileAnswer), "file")]
public abstract record ProcedureAnswer(Guid FieldId);

/// <summary>For a text and for a barcode. Blank text is no answer.</summary>
public sealed record TextAnswer(Guid FieldId, string Value) : ProcedureAnswer(FieldId);

/// <summary>For a number and for a score.</summary>
public sealed record NumberAnswer(Guid FieldId, decimal Value) : ProcedureAnswer(FieldId);

/// <summary>For a checkbox and for yes/no. `false` is a clear "no", not a missing answer.</summary>
public sealed record BooleanAnswer(Guid FieldId, bool Value) : ProcedureAnswer(FieldId);

/// <summary>For both kinds of choice. Without an option it is no answer.</summary>
public sealed record ChoiceAnswer(Guid FieldId, ImmutableArray<Guid> OptionIds) : ProcedureAnswer(FieldId);

public sealed record DateAnswer(Guid FieldId, DateOnly Value) : ProcedureAnswer(FieldId);

/// <summary>A position in degrees.</summary>
public sealed record PlaceAnswer(Guid FieldId, decimal Latitude, decimal Longitude) : ProcedureAnswer(FieldId);

/// <summary>For a photo, a signature, a sound and a file.</summary>
/// <param name="FieldId">The field.</param>
/// <param name="FileId">The file. With an empty id it is no answer, so it is no evidence either.</param>
/// <param name="ContentType">What the server found in the file. Only a preview, which has no file, takes the word of a client.</param>
/// <param name="Bytes">The size that the server counted, with the same exception.</param>
public sealed record FileAnswer(Guid FieldId, Guid FileId, string ContentType, long Bytes) : ProcedureAnswer(FieldId);
