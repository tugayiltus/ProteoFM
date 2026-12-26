using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

/// <summary>
/// The result of one comparison of a position with a center. The position itself is not kept, and the numbers of the
/// measurement go away after the days that the rule names.
/// </summary>
public sealed class PlaceCheck : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    /// <summary>The version that the condition belongs to.</summary>
    public required Guid FieldRuleVersionId { get; init; }

    public required Guid ConditionId { get; init; }

    /// <summary>The asset or the location whose center was used. For the present place of the work only this one counts.</summary>
    public required Guid TargetId { get; init; }

    public required Guid CheckedBy { get; init; }

    public required DateTimeOffset CheckedAt { get; init; }

    /// <summary>When the device measured. Empty when the time to keep it is over, like the two numbers.</summary>
    public DateTimeOffset? MeasuredAt { get; set; }

    public double? AccuracyMeters { get; set; }

    public double? DistanceMeters { get; set; }

    /// <summary>The radius of the rule at that moment.</summary>
    public required int RadiusMeters { get; init; }

    public required PlaceOutcome Outcome { get; init; }

    /// <summary>From this time on the measurement is emptied.</summary>
    public required DateTimeOffset KeepUntil { get; init; }

    /// <summary>Who decided about an uncertain result.</summary>
    public Guid? ReviewedBy { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public bool? IsAccepted { get; set; }

    public string? ReviewReason { get; set; }
}
