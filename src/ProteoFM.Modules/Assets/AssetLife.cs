using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assets;

/// <summary>
/// Writes the steps that follow from a change of the asset, in the same transaction as the change. Assets of a trial set have
/// no history, because they go away with their set.
/// </summary>
public sealed class AssetLife(ProteoDbContext context, TimeProvider clock)
{
    internal sealed record Card(DateOnly? InstalledOn, DateOnly? WarrantyStartsOn, DateOnly? WarrantyEndsOn)
    {
        public static readonly Card Empty = new(null, null, null);

        public static Card Of(Asset asset) => new(asset.InstalledOn, asset.WarrantyStartsOn, asset.WarrantyEndsOn);
    }

    /// <summary>Records a new installation day or a new warranty. A day that somebody clears leaves only the audit entry.</summary>
    internal void RecordCard(Asset asset, Card before, Guid userId)
    {
        if (asset.InstalledOn is { } installedOn && installedOn != before.InstalledOn)
        {
            Record(asset, AssetEventKind.Installation, installedOn, null, userId);
        }

        if ((asset.WarrantyStartsOn ?? asset.WarrantyEndsOn) is { } startsOn
            && (asset.WarrantyStartsOn, asset.WarrantyEndsOn) != (before.WarrantyStartsOn, before.WarrantyEndsOn))
        {
            Record(asset, AssetEventKind.Warranty, startsOn, asset.WarrantyEndsOn, userId);
        }
    }

    /// <summary>Records something that happens now, with the day at the site of the asset.</summary>
    internal async Task RecordNowAsync(
        Asset asset, AssetEventKind kind, Guid userId, string? note, CancellationToken cancellationToken,
        Guid? transferId = null)
    {
        var zone = await context.Facilities.Where(row => row.Id == asset.FacilityId).Select(row => row.TimeZone)
            .SingleAsync(cancellationToken);
        var today = TimeZoneInfo.FindSystemTimeZoneById(zone).DayOf(clock.GetUtcNow());
        Record(asset, kind, today, null, userId, note, transferId);
    }

    private void Record(
        Asset asset, AssetEventKind kind, DateOnly occurredOn, DateOnly? endsOn, Guid userId, string? note = null,
        Guid? transferId = null)
    {
        if (asset.SampleSetId is null)
        {
            context.Add(new AssetEvent
            {
                Id = Guid.CreateVersion7(),
                TenantId = asset.TenantId,
                AssetId = asset.Id,
                FacilityId = asset.FacilityId,
                Kind = kind,
                OccurredOn = occurredOn,
                EndsOn = endsOn,
                Note = note,
                TransferId = transferId,
                RecordedBy = userId,
                RecordedAt = clock.GetUtcNow(),
            });
        }
    }
}
