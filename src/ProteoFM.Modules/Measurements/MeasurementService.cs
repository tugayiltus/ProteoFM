using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

/// <summary>Keeps the measurements and their limits. Whoever plans work at the site may do it.</summary>
public sealed class MeasurementService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, MeasurementReader reader, MeasurementWriter writer,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<MeasurementDetails> CreateAsync(
        ActiveSession active, NewMeasurement request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var errors = request.Terms.Check(now);
        errors.CheckText("kind", request.Kind, Lengths.Code);
        errors.CheckText("unit", request.Unit, MeterService.LongestUnit);
        RejectedException.ThrowIfAny(errors);
        if (request.AssetId is null == request.LocationId is null)
        {
            throw MeasurementRefusals.OnePlace();
        }

        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            await context.RequireReadersAsync(
                request.Terms.Reading, await RequirePlaceAsync(scope, request.AssetId, request.LocationId, token), token);
            await RequireDeviceAsync(scope, request.Terms.DeviceId, token);
            var terms = request.Terms.Reading;
            var due = terms.NextReadingAt.ToUniversalTime();
            var meter = new Meter
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = request.AssetId,
                LocationId = request.LocationId,
                Name = terms.Name.Trim(),
                Unit = request.Unit.Trim(),
                Kind = MeterKind.Gauge,
                IntervalDays = terms.IntervalDays,
                ReadingTitle = terms.ReadingTitle.Trim(),
                ReadingWorkTypeId = terms.ReadingWorkTypeId,
                ReadingTeamId = terms.ReadingTeamId,
                NextReadingAt = due,
                AskAt = due,
                CreatedBy = active.UserId,
                CreatedAt = now,
                ChangedBy = active.UserId,
            };
            context.AddRange(meter, new MeasurementDefinition
            {
                TenantId = active.TenantId,
                MeterId = meter.Id,
                Kind = request.Kind.Trim(),
                Decimals = request.Terms.Decimals,
                DeviceId = request.Terms.DeviceId,
                ReviewsInvalidDevice = request.Terms.ReviewsInvalidDevice,
            });
            events.Audit("measurement.created", MeterSettlement.Subject, meter.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{meter.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(active.UserId, grants, meter, token);
        }, cancellationToken);
    }

    public Task<MeasurementDetails> ChangeAsync(
        ActiveSession active, Guid id, MeasurementChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        RejectedException.ThrowIfAny(change.Terms.Check(clock.GetUtcNow()));
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, change.Version, key, location, async (held, token) =>
            {
                // A measurement of an asset out of use can still be taken out of use.
                if (change.IsActive)
                {
                    await context.RequireReadersAsync(
                        change.Terms.Reading,
                        await RequirePlaceAsync(held.Scope, held.Meter.AssetId, held.Meter.LocationId, token), token);
                }

                // A device that went out of use since then can stay. Its readings wait for a planner.
                var deviceId = change.Terms.DeviceId ?? await FindHiddenDeviceAsync(held, token);
                if (deviceId != held.Definition.DeviceId)
                {
                    await RequireDeviceAsync(held.Scope, deviceId, token);
                }

                change.Terms.Reading.WriteTo(held.Meter, change.IsActive, active.UserId);
                held.Definition.Decimals = change.Terms.Decimals;
                held.Definition.DeviceId = deviceId;
                held.Definition.ReviewsInvalidDevice = change.Terms.ReviewsInvalidDevice;
                events.Audit("measurement.changed", MeterSettlement.Subject, id, active.UserId);
                return null;
            }, cancellationToken);
    }

    /// <summary>Adds a version. Readings that are there already keep the result that they had.</summary>
    public Task<MeasurementDetails> AddLimitAsync(
        ActiveSession active, Guid id, NewMeasurementLimit request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, version: null, key, location, async (held, token) =>
            {
                // A reading can have been in the way for a while, and a version never starts before now.
                var now = clock.GetUtcNow();
                RejectedException.ThrowIfAny(request.Check(now));
                if (!held.Meter.IsActive)
                {
                    throw MeasurementRefusals.OutOfUse();
                }

                var limit = new MeasurementLimit
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = held.Meter.TenantId,
                    MeterId = id,
                    Number = 1 + (await context.MeasurementLimits.Where(row => row.MeterId == id)
                        .Select(row => (int?)row.Number).MaxAsync(token) ?? 0),
                    ValidFrom = request.StartAfter(now),
                    Operator = request.Operator,
                    Lower = request.Lower,
                    Upper = request.Upper,
                    MakesWork = request.MakesWork,
                    Title = request.MakesWork ? request.Title!.Trim() : null,
                    Priority = request.MakesWork ? request.Priority : null,
                    CreatedBy = active.UserId,
                    CreatedAt = now,
                };
                context.Add(limit);
                events.Audit(
                    "measurement.limit_added", MeterSettlement.Subject, id, active.UserId, new { limitId = limit.Id });
                return null;
            }, cancellationToken);
    }

    /// <returns>The site.</returns>
    private async Task<Guid> RequirePlaceAsync(
        AccessScope scope, Guid? assetId, Guid? locationId, CancellationToken cancellationToken)
    {
        var place = assetId is not null
            ? await assets.Within(scope).Where(row => row.Id == assetId && row.IsActive)
                .Select(row => new { row.FacilityId, IsSample = row.SampleSetId != null })
                .SingleOrDefaultAsync(cancellationToken)
            : await context.LocationsWithin(scope).Where(row => row.Id == locationId && row.IsActive)
                .Select(row => new { row.FacilityId, IsSample = row.SampleSetId != null })
                .SingleOrDefaultAsync(cancellationToken);
        if (place is null)
        {
            throw WorkOrderRefusals.WrongTarget(assetId is null ? "locationId" : "assetId");
        }

        return place.IsSample ? throw WorkOrderRefusals.SampleNotAllowed() : place.FacilityId;
    }

    /// <returns>The device, when the person was not shown that there is one, so that saving does not remove it unseen.</returns>
    private async Task<Guid?> FindHiddenDeviceAsync(HeldMeasurement held, CancellationToken cancellationToken) =>
        held.Definition.DeviceId is { } id
            && !await assets.Within(MeasurementReader.ScopeOf(held.Grants)).AnyAsync(row => row.Id == id, cancellationToken)
                ? id : null;

    private async Task RequireDeviceAsync(AccessScope scope, Guid? deviceId, CancellationToken cancellationToken)
    {
        if (deviceId is not null && !await assets.Within(scope).AnyAsync(
            row => row.Id == deviceId && row.IsActive && row.SampleSetId == null, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("deviceId");
        }
    }
}
