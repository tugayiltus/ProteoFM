using System.Text.Json.Serialization;

namespace ProteoFM.Modules.FieldRules;

/// <summary>The moment at which a condition has to be met.</summary>
public enum FieldStage
{
    /// <summary>Before the work exists.</summary>
    Create,

    /// <summary>Before the assigned person starts it.</summary>
    Start,

    /// <summary>Before each change in an inspection of the work.</summary>
    Step,

    /// <summary>Before the work is delivered for review.</summary>
    HandIn,
}

public enum FieldConditionKind
{
    /// <summary>The person belongs to one of the teams or departments.</summary>
    AllowedGroups,

    /// <summary>Only this one person.</summary>
    AuthorizedPerson,

    /// <summary>The person is within a radius around the center of the facility or the asset.</summary>
    Place,

    /// <summary>A picture that the camera took for this condition. A file from the gallery does not count.</summary>
    LivePicture,

    /// <summary>A picture or a document of the present round of work. A sound recording has a condition of its own.</summary>
    Evidence,

    /// <summary>The person declares to have read a document.</summary>
    DocumentRead,

    /// <summary>The person declares to have watched a video. Nobody checks it.</summary>
    VideoWatched,

    SoundRecording,

    /// <summary>A picture of the signature of the person who reported. It is no qualified electronic signature.</summary>
    ReporterSignature,

    /// <summary>A last measured value with a unit that the person confirms.</summary>
    FinalMeasurement,

    /// <summary>The note about the solution has a least length.</summary>
    SolutionNote,
}

/// <summary>Whose center a distance is measured from.</summary>
public enum PlaceTarget
{
    Facility,
    Asset,
}

public enum MeasuredQuantity
{
    Pressure,
    Temperature,
    Acidity,
}

public enum MeasuredUnit
{
    Bar,
    Kilopascal,
    Megapascal,
    PoundPerSquareInch,
    Celsius,
    Fahrenheit,
    Kelvin,
    Ph,
}

/// <summary>One thing that has to be true at one stage. Each kind uses its own fields only.</summary>
/// <param name="Id">Chosen by the client. It stays the same from version to version.</param>
/// <param name="Stage">When it has to be true.</param>
/// <param name="Kind">What has to be true.</param>
/// <param name="TeamIds">Allowed groups: a member of one of these teams.</param>
/// <param name="DepartmentIds">Allowed groups: a member of one of these departments.</param>
/// <param name="MemberId">Authorized person: the membership.</param>
/// <param name="Target">Place: whose center counts.</param>
/// <param name="RadiusMeters">Place: 10 to 100,000 meters.</param>
/// <param name="KeepDays">Place: for how long the measurement is kept, 1 to 365 days.</param>
/// <param name="Subject">Document or video: which one. Measurement: what is measured.</param>
/// <param name="Quantity">Measurement: pressure, temperature or acidity.</param>
/// <param name="Unit">Measurement: the unit that the person confirms.</param>
/// <param name="Least">Measurement: a lower value is a finding.</param>
/// <param name="Most">Measurement: a higher value is a finding.</param>
/// <param name="LeastCharacters">Solution note: 1 to 4,000 characters.</param>
public sealed record FieldCondition(
    [property: JsonRequired] Guid Id, [property: JsonRequired] FieldStage Stage,
    [property: JsonRequired] FieldConditionKind Kind, IReadOnlyList<Guid>? TeamIds = null,
    IReadOnlyList<Guid>? DepartmentIds = null, Guid? MemberId = null, PlaceTarget? Target = null,
    int? RadiusMeters = null, int? KeepDays = null, string? Subject = null, MeasuredQuantity? Quantity = null,
    MeasuredUnit? Unit = null, decimal? Least = null, decimal? Most = null, int? LeastCharacters = null);
