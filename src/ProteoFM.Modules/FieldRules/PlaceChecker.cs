using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.FieldRules;

/// <summary>What the device of a person measured. It is compared and then forgotten.</summary>
/// <param name="AccuracyMeters">The radius of the circle in which the device believes to be.</param>
/// <param name="MeasuredAt">When the device measured, not when it sent.</param>
public sealed record Position(
    [property: JsonRequired] double Latitude, [property: JsonRequired] double Longitude,
    [property: JsonRequired] double AccuracyMeters, [property: JsonRequired] DateTimeOffset MeasuredAt);

/// <summary>The work whose place is checked.</summary>
internal sealed record PlaceToCheck(
    Guid WorkOrderId, Guid TenantId, Guid FacilityId, Guid? AssetId, Guid FieldRuleVersionId, Guid UserId);

/// <summary>Compares a position with the center that a condition names.</summary>
public sealed class PlaceChecker(ProteoDbContext context, TimeProvider clock)
{
    /// <summary>An older measurement says where the person was, not where the person is.</summary>
    private static readonly TimeSpan OldestMeasurement = TimeSpan.FromMinutes(5);

    /// <summary>The clocks of phones are not exact.</summary>
    private static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(1);

    /// <summary>Adds the result to the context. The caller decides what it means and saves it.</summary>
    internal async Task<PlaceCheck> CheckAsync(
        PlaceToCheck place, FieldCondition condition, Position position, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        RejectedException.ThrowIfAny(ErrorsOf(position));
        if (position.MeasuredAt < now - OldestMeasurement || position.MeasuredAt > now + ClockDifference)
        {
            throw FieldRuleRefusals.WrongPositionTime();
        }

        var center = await FindCenterAsync(place, condition, cancellationToken);
        var radius = condition.RadiusMeters!.Value;
        var distance = PlaceMath.DistanceMeters(
            center.Latitude, center.Longitude, position.Latitude, position.Longitude);
        var check = new PlaceCheck
        {
            Id = Guid.CreateVersion7(),
            TenantId = place.TenantId,
            WorkOrderId = place.WorkOrderId,
            FieldRuleVersionId = place.FieldRuleVersionId,
            ConditionId = condition.Id,
            TargetId = TargetOf(condition, place.FacilityId, place.AssetId)!.Value,
            CheckedBy = place.UserId,
            CheckedAt = now,
            MeasuredAt = position.MeasuredAt.ToUniversalTime(),
            AccuracyMeters = position.AccuracyMeters,
            DistanceMeters = distance,
            RadiusMeters = radius,
            Outcome = PlaceMath.Judge(distance, position.AccuracyMeters, radius),
            KeepUntil = now.AddDays(condition.KeepDays!.Value),
        };
        context.Add(check);
        return check;
    }

    /// <summary>The asset or the location that the condition means. Null when the work names no asset.</summary>
    internal static Guid? TargetOf(FieldCondition condition, Guid facilityId, Guid? assetId) =>
        condition.Target == PlaceTarget.Asset ? assetId : facilityId;

    private async Task<PlaceCenter> FindCenterAsync(
        PlaceToCheck place, FieldCondition condition, CancellationToken cancellationToken)
    {
        var centers = condition.Target == PlaceTarget.Asset
            ? context.PlaceCenters.Where(row => row.AssetId != null && row.AssetId == place.AssetId)
            : context.PlaceCenters.Where(row => row.FacilityId == place.FacilityId);
        return await centers.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw FieldRuleRefusals.NoCenter();
    }

    internal static Dictionary<string, string[]> ErrorsOf(Position position)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckCoordinate("latitude", position.Latitude, PlaceMath.LargestLatitude);
        errors.CheckCoordinate("longitude", position.Longitude, PlaceMath.LargestLongitude);
        if (!double.IsFinite(position.AccuracyMeters) || position.AccuracyMeters <= 0)
        {
            errors["accuracyMeters"] = ["not_supported"];
        }

        return errors;
    }
}
