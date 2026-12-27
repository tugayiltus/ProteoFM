using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Records calibrations. A value outside the tolerance opens one finding in the same transaction.</summary>
public sealed class CalibrationService(
    ProteoDbContext context, OrganizationAccess access, ControlAssets assets, CalibrationReader reader,
    CorrectiveWork correctiveWork, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<CalibrationItem> CreateAsync(
        ActiveSession active, NewCalibration request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        request.Validate(now);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = AccessRules.ScopeOf(grants, Permission.ViewAssets) ?? throw ControlRefusals.Forbidden();
            var facilityId = await assets.RequireAsync(scope, request.AssetId, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, facilityId)
                && !AssignmentRules.IsTechnician(grants, facilityId))
            {
                throw ControlRefusals.Forbidden();
            }

            var isWithin = Math.Abs(request.MeasuredValue - request.ReferenceValue) <= request.Tolerance;
            var measuredAt = request.MeasuredAt.ToUniversalTime();
            var calibration = new Calibration
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = request.AssetId,
                Name = request.Name.Trim(),
                ReferenceValue = request.ReferenceValue,
                Tolerance = request.Tolerance,
                MeasuredValue = request.MeasuredValue,
                Unit = request.Unit.Trim(),
                IsWithinTolerance = isWithin,

                // The database keeps whole microseconds.
                MeasuredAt = measuredAt.AddTicks(-(measuredAt.Ticks % TimeSpan.TicksPerMicrosecond)),
                Note = ControlPlanTerms.Trimmed(request.Note),
                FindingId = isWithin ? null : await OpenFindingAsync(active, request, facilityId, now, token),
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            context.Add(calibration);
            events.Audit("calibration.created", Calibration.Subject, calibration.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{calibration.Id}");

            // The same measurement a second time takes its finding back with it.
            await context.SaveOrRejectAsync("calibration.already_recorded", token);
            return await reader.DescribeAsync(calibration, token);
        }, cancellationToken);
    }

    private async Task<Guid> OpenFindingAsync(
        ActiveSession active, NewCalibration request, Guid facilityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var finding = new Finding
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            FacilityId = facilityId,
            AssetId = request.AssetId,
            LocationId = await context.Assets.Where(row => row.Id == request.AssetId).Select(row => row.LocationId)
                .SingleAsync(cancellationToken),
            Title = request.Name.Trim(),
            Description = Describe(request),
            Severity = FindingRules.SeverityOf(isCriticalQuestion: false),
            CreatedBy = active.UserId,
            CreatedAt = now,
        };
        context.Add(finding);
        events.Audit("finding.created", Finding.Subject, finding.Id, active.UserId);
        await correctiveWork.FollowRuleAsync(finding, cancellationToken);
        return finding.Id;
    }

    /// <summary>Only numbers and signs, because people of every language read it.</summary>
    private static string Describe(NewCalibration request)
    {
        var unit = request.Unit.Trim();
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{request.MeasuredValue:0.######} {unit} ({request.ReferenceValue:0.######} ± {request.Tolerance:0.######} {unit})");
    }
}
