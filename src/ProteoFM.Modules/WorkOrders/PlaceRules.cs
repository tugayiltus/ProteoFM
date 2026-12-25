using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Locations;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Checks that a place and an asset belong to the facility of a record.</summary>
public sealed class PlaceRules(ProteoDbContext context)
{
    /// <summary>Checks them for a new record, and tells the place: the chosen one, or the one of the asset.</summary>
    internal async Task<Guid?> FindAsync(
        Guid facilityId, Guid? locationId, Guid? assetId, CancellationToken cancellationToken)
    {
        if (!await context.LocationNodes.AnyAsync(
            row => row.Id == facilityId && row.Kind == LocationKind.Facility && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("facilityId");
        }

        return await FindAsync(facilityId, locationId, assetId, current: null, cancellationToken);
    }

    /// <summary>
    /// Checks them for a change. What the record already names may be inactive, and its asset may have moved to
    /// another facility since.
    /// </summary>
    internal Task<Guid?> FindAsync(
        WorkOrder current, Guid? locationId, Guid? assetId, CancellationToken cancellationToken) =>
        FindAsync(current.FacilityId, locationId, assetId, current, cancellationToken);

    private async Task<Guid?> FindAsync(
        Guid facilityId, Guid? locationId, Guid? assetId, WorkOrder? current, CancellationToken cancellationToken)
    {
        var knownLocation = current?.LocationId;
        if (locationId is not null && !await context.Locations.AnyAsync(
            row => row.Id == locationId && row.FacilityId == facilityId && (row.IsActive || row.Id == knownLocation),
            cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("locationId");
        }

        if (assetId is null)
        {
            return locationId;
        }

        var knownAsset = current?.AssetId;
        var asset = await context.Assets.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == assetId && (row.Id == knownAsset || (row.FacilityId == facilityId && row.IsActive)),
            cancellationToken)
            ?? throw WorkOrderRefusals.WrongTarget("assetId");

        // The place of an asset that has moved away is not a place of this facility.
        return locationId ?? (asset.FacilityId == facilityId ? asset.LocationId : null);
    }
}
