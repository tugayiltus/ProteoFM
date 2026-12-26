using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>The assets that controls, certificates and calibrations belong to. The present site decides about the rights.</summary>
public sealed class ControlAssets(ProteoDbContext context, AssetReader assets, TimeProvider clock)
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
        await context.Assets.AsNoTracking().Where(row => ids.Contains(row.Id))
            .Join(context.Facilities, row => row.FacilityId, site => site.Id, (row, site) => new { row, site.TimeZone })
            .ToDictionaryAsync(
                found => found.row.Id, found => new ControlledAsset(
                    new AssetReference(found.row.Id, found.row.Code, found.row.Name, found.row.SampleSetId != null),
                    found.row.FacilityId, DayIn(found.TimeZone)),
                cancellationToken);

    /// <summary>
    /// Each asset with the present day at its site, or a day after it, so that a filter compares in the database. All sites
    /// have the day of UTC, the one before or the one after.
    /// </summary>
    internal async Task<IQueryable<DatedAsset>> DatedAsync(int daysAhead, CancellationToken cancellationToken)
    {
        var sites = await context.Facilities.AsNoTracking().Select(site => new { site.Id, site.TimeZone })
            .ToListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var ahead = sites.Where(site => DayIn(site.TimeZone) > today).Select(site => site.Id).ToList();
        var behind = sites.Where(site => DayIn(site.TimeZone) < today).Select(site => site.Id).ToList();
        var (day, next, previous) =
            (today.AddDays(daysAhead), today.AddDays(daysAhead + 1), today.AddDays(daysAhead - 1));
        return context.Assets.Select(asset => new DatedAsset
        {
            Id = asset.Id,
            IsActive = asset.IsActive,
            Day = ahead.Contains(asset.FacilityId) ? next : behind.Contains(asset.FacilityId) ? previous : day,
        });
    }

    private DateOnly DayIn(string timeZone) => TimeZoneInfo.FindSystemTimeZoneById(timeZone).DayOf(clock.GetUtcNow());

    /// <summary>The names of accounts, for the history.</summary>
    internal async Task<IReadOnlyDictionary<Guid, string>> ReadUsersAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        await context.MemberProfiles.AsNoTracking().Where(row => userIds.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);

    /// <param name="Reference">What names the asset.</param>
    /// <param name="FacilityId">Its present site.</param>
    /// <param name="Today">The present day there.</param>
    internal sealed record ControlledAsset(AssetReference Reference, Guid FacilityId, DateOnly Today);

    internal sealed class DatedAsset
    {
        public required Guid Id { get; init; }

        public required bool IsActive { get; init; }

        public required DateOnly Day { get; init; }
    }
}
