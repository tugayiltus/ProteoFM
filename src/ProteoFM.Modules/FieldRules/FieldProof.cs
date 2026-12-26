using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

/// <summary>What the client says about how a picture came to be.</summary>
public enum PictureOrigin
{
    /// <summary>The client opened the camera for this picture.</summary>
    Camera,

    /// <summary>The person picked a file that existed before.</summary>
    Gallery,

    /// <summary>The person or the device did not allow the camera, so there is no picture.</summary>
    PermissionRefused,
}

/// <summary>How sure it is that a picture was taken with the camera at that moment.</summary>
public enum PictureSource
{
    /// <summary>Only the client says so. No browser can prove it, so there is no better value.</summary>
    NotProven,
}

/// <summary>
/// What a person recorded for one condition of a work order. It is never changed. It counts for this person, in the round
/// of work in which it was recorded.
/// </summary>
public sealed class FieldProof : ITenantOwned
{
    internal const int Precision = 18;
    internal const int Scale = 6;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>The version that the condition belongs to.</summary>
    public required Guid FieldRuleVersionId { get; init; }

    public required Guid ConditionId { get; init; }

    public required FieldConditionKind Kind { get; init; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>The picture. Empty again when the check for harmful content refused the file.</summary>
    public Guid? FileId { get; set; }

    /// <summary>The measured value, in the unit that the person confirmed.</summary>
    public decimal? Value { get; init; }

    public MeasuredUnit? Unit { get; init; }

    /// <summary>Set for a live picture only.</summary>
    public PictureSource? Source { get; init; }
}
