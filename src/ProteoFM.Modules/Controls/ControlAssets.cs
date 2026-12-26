using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>The assets that controls, certificates and calibrations belong to. The present site decides about the rights.</summary>
public sealed class ControlAssets(ProteoDbContext context, AssetReader assets)
{
    internal IQueryable<Asset> Within(AccessScope scope, Guid? facilityId = null, Guid? assetId = null) =>
        assets.Within(scope).Where(row =>
            (facilityId == null || row.FacilityId == facilityId) && (assetId == null || row.Id == assetId));

    /// <summary>The site of an asset in use. An example asset is refused, because nothing real can be proved with it.</summary>
    internal async Task<Guid> RequireAsync(AccessScope scope, Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await assets.Within(scope).Where(row => row.Id == assetId && row.IsActive)
            .Select(row => new { row.FacilityId, IsSample = row.SampleSetId != null })
            .SingleOrDefaultAsync(cancellationToken) ?? throw ControlRefusals.WrongTarget("assetId");
        return asset.IsSample ? throw WorkOrderRefusals.SampleNotAllowed() : asset.FacilityId;
    }

    internal async Task<IReadOnlyDictionary<Guid, ControlledAsset>> ReadAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await context.Assets.AsNoTracking().Where(row => ids.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new ControlledAsset(
                new AssetReference(row.Id, row.Code, row.Name, row.SampleSetId != null), row.FacilityId),
            cancellationToken);

    /// <summary>The names of accounts, for the history.</summary>
    internal async Task<IReadOnlyDictionary<Guid, string>> ReadUsersAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        await context.MemberProfiles.AsNoTracking().Where(row => userIds.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);

    internal sealed record ControlledAsset(AssetReference Reference, Guid FacilityId);
}
