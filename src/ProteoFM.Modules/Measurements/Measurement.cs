using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

/// <summary>When a value is outside the limits. The limit itself is outside only for the operators that name it.</summary>
public enum LimitOperator
{
    Above,
    AtOrAbove,
    Below,
    AtOrBelow,

    /// <summary>Below the lower limit or above the upper one.</summary>
    Outside,
}

/// <summary>
/// Makes a gauge a measurement that has to stay inside limits. The name, the unit, the interval and the responsible team stand
/// on the meter, so one planner asks for both kinds of readings (ADR-0057).
/// </summary>
public sealed class MeasurementDefinition : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    /// <summary>What is measured in the words of the organization, for example voltage. It never changes.</summary>
    public required string Kind { get; init; }

    /// <summary>The precision: so many decimals a value can have.</summary>
    public required int Decimals { get; set; }

    /// <summary>The asset with which people measure.</summary>
    public Guid? DeviceId { get; set; }

    /// <summary>The policy of the organization: a reading of a device that is not valid waits for a planner.</summary>
    public required bool ReviewsInvalidDevice { get; set; }
}

/// <summary>One version of the limits. It is only added, so an old reading is always compared with what counted then.</summary>
public sealed class MeasurementLimit : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    /// <summary>1 for the first version.</summary>
    public required int Number { get; init; }

    /// <summary>It counts for readings that were taken from this moment on, until a later version counts.</summary>
    public required DateTimeOffset ValidFrom { get; init; }

    public required LimitOperator Operator { get; init; }

    public decimal? Lower { get; init; }

    public decimal? Upper { get; init; }

    /// <summary>A value outside makes corrective work for the responsible team.</summary>
    public required bool MakesWork { get; init; }

    /// <summary>Set exactly when it makes work.</summary>
    public string? Title { get; init; }

    /// <summary>Set exactly when it makes work.</summary>
    public WorkPriority? Priority { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public bool IsBrokenBy(decimal value) => IsBroken(Operator, Lower, Upper, value);

    internal static bool IsBroken(LimitOperator limit, decimal? lower, decimal? upper, decimal value) => limit switch
    {
        LimitOperator.Above => value > upper,
        LimitOperator.AtOrAbove => value >= upper,
        LimitOperator.Below => value < lower,
        LimitOperator.AtOrBelow => value <= lower,
        LimitOperator.Outside => value < lower || value > upper,
        _ => throw new InvalidOperationException($"The operator {limit} is not known."),
    };
}

/// <summary>The time from a value outside the limits until a value inside them. A measurement has at most one that is open.</summary>
public sealed class MeasurementAlarm : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    public required Guid LimitId { get; init; }

    /// <summary>The first reading outside.</summary>
    public required Guid ReadingId { get; init; }

    /// <summary>The corrective work. Empty when the limit makes none, or when nobody could get it.</summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>When the first value outside was read.</summary>
    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }

    /// <summary>The first reading that was inside again.</summary>
    public Guid? EndingReadingId { get; set; }

    /// <summary>When that value was read. The work does not end with it.</summary>
    public DateTimeOffset? EndedAt { get; set; }
}

/// <summary>What a planner decided about a reading that waited. It is only added.</summary>
public sealed class MeasurementReview : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ReadingId { get; init; }

    /// <summary>False keeps the reading in the history, but it never counts.</summary>
    public required bool IsAccepted { get; init; }

    public required string Reason { get; init; }

    public required Guid DecidedBy { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }
}
