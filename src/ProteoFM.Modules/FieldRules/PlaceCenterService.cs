using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.FieldRules;

/// <param name="Version">0 as long as nobody entered a center.</param>
public sealed record PlaceCenterDetails(double? Latitude, double? Longitude, int Version);

/// <param name="Version">The version the change is based on. 0 for the first center.</param>
public sealed record PlaceCenterInput(
    [property: JsonRequired] int Version, [property: JsonRequired] double Latitude,
    [property: JsonRequired] double Longitude);

/// <summary>Keeps the centers of facilities and assets, for the conditions about a place.</summary>
public sealed class PlaceCenterService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events)
{
    public Task<PlaceCenterDetails> ReadAsync(
        ActiveSession active, PlaceTarget target, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, PermissionFor(target), async (scope, token) =>
        {
            await RequireAsync(scope, target, id, token);
            return Describe(await FindAsync(target, id, token));
        }, cancellationToken);

    public Task<PlaceCenterDetails> SetAsync(
        ActiveSession active, PlaceTarget target, Guid id, PlaceCenterInput input, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        return access.ExecuteAsync(active, PermissionFor(target), async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, PermissionFor(target), token);
            if (await RequireAsync(scope, target, id, token))
            {
                // Samples are deleted with everything that belongs to them, and a center would stay behind.
                throw WorkOrderRefusals.SampleNotAllowed();
            }

            var errors = new Dictionary<string, string[]>();
            errors.CheckCoordinate("latitude", input.Latitude, PlaceMath.LargestLatitude);
            errors.CheckCoordinate("longitude", input.Longitude, PlaceMath.LargestLongitude);
            RejectedException.ThrowIfAny(errors);
            var center = await FindAsync(target, id, token);
            if ((center?.Version ?? 0) != input.Version)
            {
                throw FieldRuleRefusals.Changed();
            }

            if (center is null)
            {
                center = new PlaceCenter
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    FacilityId = target == PlaceTarget.Facility ? id : null,
                    AssetId = target == PlaceTarget.Asset ? id : null,
                    Latitude = input.Latitude,
                    Longitude = input.Longitude,
                };
                context.Add(center);
            }
            else
            {
                (center.Latitude, center.Longitude) = (input.Latitude, input.Longitude);
                center.Version++;
            }

            var (action, subject) = target == PlaceTarget.Facility
                ? ("location.center_set", LocationReader.Subject)
                : ("asset.center_set", AssetReader.Subject);
            events.Audit(action, subject, id, active.UserId, new { center.Version });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return Describe(center);
        }, cancellationToken);
    }

    private static Permission PermissionFor(PlaceTarget target) =>
        target == PlaceTarget.Facility ? Permission.ManageLocations : Permission.ManageAssets;

    /// <returns>Whether the record is a sample.</returns>
    private async Task<bool> RequireAsync(
        AccessScope scope, PlaceTarget target, Guid id, CancellationToken cancellationToken)
    {
        var records = target == PlaceTarget.Facility
            ? context.Facilities.Where(row => row.Id == id)
                .Select(row => new { FacilityId = row.Id, IsSample = row.SampleSetId != null })
            : context.Assets.Where(row => row.Id == id)
                .Select(row => new { row.FacilityId, IsSample = row.SampleSetId != null });
        return await records.SingleOrDefaultAsync(cancellationToken) is { } record && scope.Includes(record.FacilityId)
            ? record.IsSample
            : throw FieldRuleRefusals.NotFound();
    }

    private Task<PlaceCenter?> FindAsync(PlaceTarget target, Guid id, CancellationToken cancellationToken) =>
        context.PlaceCenters.SingleOrDefaultAsync(
            row => target == PlaceTarget.Facility ? row.FacilityId == id : row.AssetId == id, cancellationToken);

    private static PlaceCenterDetails Describe(PlaceCenter? center) =>
        new(center?.Latitude, center?.Longitude, center?.Version ?? 0);
}
