using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

/// <summary>
/// One reason why the values of a measuring device are not trusted. Every registered check is asked (ADR-0057).
/// </summary>
public interface IDeviceCheck
{
    /// <param name="deviceId">The asset with which somebody measured.</param>
    /// <param name="observedAt">When it was used.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Null when nothing speaks against the reading.</returns>
    Task<ReviewReason?> FindReasonAsync(Guid deviceId, DateTimeOffset observedAt, CancellationToken cancellationToken);
}

internal static class DeviceChecks
{
    /// <returns>The first reason for which a reading with the device of the measurement has to wait, or null.</returns>
    public static async Task<ReviewReason?> FindReasonAsync(
        this IEnumerable<IDeviceCheck> checks, MeasurementDefinition definition, DateTimeOffset observedAt,
        CancellationToken cancellationToken)
    {
        if (definition is { ReviewsInvalidDevice: true, DeviceId: { } deviceId })
        {
            foreach (var check in checks)
            {
                if (await check.FindReasonAsync(deviceId, observedAt, cancellationToken) is { } reason)
                {
                    return reason;
                }
            }
        }

        return null;
    }
}

/// <summary>A device that is out of use, down or faulty now. Nobody keeps since when, so an older reading waits too.</summary>
public sealed class DeviceInUseCheck(ProteoDbContext context) : IDeviceCheck
{
    public async Task<ReviewReason?> FindReasonAsync(
        Guid deviceId, DateTimeOffset observedAt, CancellationToken cancellationToken) =>
        await context.Assets.AnyAsync(
            row => row.Id == deviceId && row.IsActive && row.OperatingStatus != OperatingStatus.Down
                && row.OperatingStatus != OperatingStatus.Faulty,
            cancellationToken) ? null : ReviewReason.DeviceOutOfUse;
}

/// <summary>
/// A device whose calibration had ended on the day of the reading, as a day at the site of the device. The controls of the
/// type calibration say until when it holds (ADR-0055). A device without such a control in use has no calibration that ends.
/// </summary>
public sealed class CalibrationCheck(ProteoDbContext context) : IDeviceCheck
{
    public async Task<ReviewReason?> FindReasonAsync(
        Guid deviceId, DateTimeOffset observedAt, CancellationToken cancellationToken)
    {
        var plans = await context.ControlPlans.AsNoTracking()
            .Where(plan => plan.AssetId == deviceId && plan.Type == ControlType.Calibration && plan.IsActive)
            .ToListAsync(cancellationToken);
        if (plans.Count == 0)
        {
            return null;
        }

        var facilityId = await context.Assets.Where(row => row.Id == deviceId).Select(row => row.FacilityId)
            .SingleAsync(cancellationToken);
        var day = (await context.FindZoneAsync(facilityId, cancellationToken)).DayOf(observedAt);
        var ids = plans.ConvertAll(plan => plan.Id);
        var passed = await context.ControlRecords.AsNoTracking()
            .Where(record => ids.Contains(record.PlanId) && record.Outcome == ControlOutcome.Passed)
            .ToListAsync(cancellationToken);
        return plans.Exists(plan => HadEnded(plan, passed.FindAll(record => record.PlanId == plan.Id), day))
            ? ReviewReason.CalibrationEnded : null;
    }

    /// <summary>
    /// The present due day answers for now. For an older reading, a calibration that was made only after the reading does not
    /// close the gap before it, unless another one that had passed still held on that day.
    /// </summary>
    private static bool HadEnded(ControlPlan plan, List<ControlRecord> passed, DateOnly day) =>
        plan.NextDueOn < day
        || (passed.Exists(record => record.DueOn < day && day < record.PerformedOn)
            && !passed.Exists(record =>
                record.PerformedOn <= day && plan.Unit.After(record.PerformedOn, plan.Every, 1) >= day));
}
