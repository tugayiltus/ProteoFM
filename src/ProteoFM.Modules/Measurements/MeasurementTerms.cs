using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

/// <summary>What people may change on a measurement.</summary>
/// <param name="Reading">The name, the interval and the work that asks for a reading. Its team is the responsible one.</param>
/// <param name="Decimals">0 to 4. A value with more decimals is refused.</param>
/// <param name="DeviceId">The asset with which people measure. Null when it does not matter.</param>
/// <param name="ReviewsInvalidDevice">
/// True keeps a reading back until a planner accepts it, when its device was not valid. False lets it count at once.
/// </param>
public sealed record MeasurementTerms(
    [property: JsonRequired] MeterTerms Reading, [property: JsonRequired] int Decimals, Guid? DeviceId,
    [property: JsonRequired] bool ReviewsInvalidDevice)
{
    internal Dictionary<string, string[]> Check(DateTimeOffset now)
    {
        var errors = Reading.Check(now);
        if (Decimals is < 0 or > MeterValues.Decimals)
        {
            errors["decimals"] = ["measurement.decimals_range"];
        }

        return errors;
    }
}

/// <param name="AssetId">The measurement stays with this asset. Either this or the location.</param>
/// <param name="LocationId">The measurement stays at this building, floor or area.</param>
/// <param name="Kind">What is measured, at most 50 characters, for example voltage. It never changes.</param>
/// <param name="Unit">At most 20 characters, for example V. It never changes.</param>
/// <param name="Terms">What can change later.</param>
public sealed record NewMeasurement(
    Guid? AssetId, Guid? LocationId, string Kind, string Unit, [property: JsonRequired] MeasurementTerms Terms);

/// <param name="Version">The version that the person saw. Each reading makes a new one.</param>
/// <param name="IsActive">False takes the measurement out of use. Its history stays.</param>
/// <param name="Terms">What the measurement says from now on.</param>
public sealed record MeasurementChange(
    [property: JsonRequired] int Version, [property: JsonRequired] bool IsActive,
    [property: JsonRequired] MeasurementTerms Terms);

/// <summary>A new version of the limits. The versions before it stay as they are.</summary>
/// <param name="ValidFrom">It counts for readings from this moment on. Null means now. It is never in the past.</param>
/// <param name="Operator">When a value is outside.</param>
/// <param name="Lower">Only for the operators that look below, and for outside.</param>
/// <param name="Upper">Only for the operators that look above, and for outside.</param>
/// <param name="MakesWork">A value outside makes corrective work for the responsible team.</param>
/// <param name="Title">The title of this work. Only when it makes work.</param>
/// <param name="Priority">How urgent this work is. Only when it makes work.</param>
public sealed record NewMeasurementLimit(
    DateTimeOffset? ValidFrom, [property: JsonRequired] LimitOperator Operator, decimal? Lower, decimal? Upper,
    [property: JsonRequired] bool MakesWork, string? Title, WorkPriority? Priority)
{
    private const int StartYears = 10;

    /// <summary>A form names no seconds, so the present minute is not in the past.</summary>
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    internal Dictionary<string, string[]> Check(DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>();
        CheckLimit(errors, "lower", Lower, Operator is LimitOperator.Below or LimitOperator.AtOrBelow or LimitOperator.Outside);
        CheckLimit(errors, "upper", Upper, Operator is LimitOperator.Above or LimitOperator.AtOrAbove or LimitOperator.Outside);
        if (errors.Count == 0 && Lower >= Upper)
        {
            errors["upper"] = ["measurement.limit_order"];
        }

        if (MakesWork)
        {
            errors.CheckText("title", Title, Lengths.Name);
            if (Priority is null)
            {
                errors["priority"] = ["required"];
            }
        }

        if (ValidFrom <= now - Minute || ValidFrom > now.AddYears(StartYears))
        {
            errors["validFrom"] = ["measurement.valid_from_range"];
        }

        return errors;
    }

    /// <summary>A start inside the present minute is now, so a reading before it keeps its old limits.</summary>
    internal DateTimeOffset StartAfter(DateTimeOffset now) =>
        ValidFrom is { } start && start > now ? start.ToUniversalTime() : now;

    private static void CheckLimit(Dictionary<string, string[]> errors, string field, decimal? value, bool isNeeded)
    {
        if (isNeeded && value is null)
        {
            errors[field] = ["required"];
        }
        else if (!isNeeded && value is not null)
        {
            errors[field] = ["measurement.limit_not_used"];
        }
        else if (value is { } limit && !MeterValues.CanBeStored(limit))
        {
            errors[field] = ["meter.value_range"];
        }
    }
}

/// <param name="Value">It has at most the decimals of the measurement.</param>
/// <param name="Unit">The unit in which it was read. Another one than that of the measurement is refused.</param>
/// <param name="ObservedAt">When it was read. Null means now, but only without an origin.</param>
/// <param name="WorkOrderId">Open work of this measurement during which it was read. Null for none.</param>
/// <param name="Origin">The system that sends it, at most 50 characters. Null for a person who types it in.</param>
/// <param name="ExternalId">
/// The identifier of that system, at most 200 characters. The same reading counts once, also when it was sent to a meter.
/// </param>
public sealed record NewMeasurementReading(
    [property: JsonRequired] decimal Value, string Unit, DateTimeOffset? ObservedAt, Guid? WorkOrderId,
    string? Origin, string? ExternalId);

/// <param name="IsAccepted">True lets the reading count. False keeps it in the history only.</param>
/// <param name="Reason">Why.</param>
public sealed record MeasurementDecision([property: JsonRequired] bool IsAccepted, string Reason);

internal static class MeasurementRefusals
{
    public static RejectedException OutOfUse() => new(RejectionKind.Conflict, "measurement.out_of_use");

    /// <summary>The reading counts already, or somebody decided about it before.</summary>
    public static RejectedException NotWaiting() => new(RejectionKind.Conflict, "measurement.not_waiting");

    public static RejectedException WrongWork() => new(RejectionKind.Mismatch, "measurement.wrong_work")
    {
        Errors = new Dictionary<string, string[]> { ["workOrderId"] = ["measurement.wrong_work"] },
    };

    public static RejectedException OnePlace() => new(RejectionKind.Invalid, "validation.failed")
    {
        Errors = new Dictionary<string, string[]> { ["assetId"] = ["measurement.one_place"] },
    };
}
