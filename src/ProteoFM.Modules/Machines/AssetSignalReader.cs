using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.Modules.Machines;

/// <summary>What an asset says about itself: its channels with their last value, the use of its submeters, and the open events of its machine.</summary>
public sealed class AssetSignalReader(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, ChannelReader channels,
    MachineEventReader machines, SeriesReader series)
{
    private const int MostAlarms = 100;

    public Task<AssetSignals> ReadAsync(ActiveSession active, Guid assetId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var asset = await assets.FindAsync(scope, assetId, token);
            var devices = machines.Devices(scope, facilityId: null, asset.Id);
            var open = context.MachineAlarms.AsNoTracking()
                .Where(row => row.EndedAt == null && devices.Any(device => device.Id == row.DeviceId));
            var latest = await open.OrderByDescending(row => row.OpenedAt).ThenByDescending(row => row.Id)
                .Take(MostAlarms).ToListAsync(token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            return new AssetSignals(
                await ReadChannelsAsync(scope, asset.Id, token), await series.ReadSubmetersAsync(scope, asset.Id, token),
                await machines.DescribeAsync(latest, grants, active.UserId, token), await open.CountAsync(token));
        }, cancellationToken);
    }

    private async Task<IReadOnlyList<SignalChannel>> ReadChannelsAsync(
        AccessScope scope, Guid assetId, CancellationToken cancellationToken)
    {
        var meters = channels.Meters(scope);
        var rows = await context.Channels.AsNoTracking()
            .Where(row => row.IsActive && meters.Any(meter => meter.Id == row.MeterId && meter.AssetId == assetId))
            .OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(cancellationToken);
        var ids = rows.ConvertAll(row => row.Id);
        var samples = await context.Channels.Where(row => ids.Contains(row.Id))
            .Select(row => context.Samples.Where(sample => sample.ChannelId == row.Id)
                .OrderByDescending(sample => sample.ObservedAt).FirstOrDefault())
            .ToListAsync(cancellationToken);
        var meterIds = rows.Where(row => row.Source is ChannelSource.Manual).Select(row => row.MeterId).ToList();
        var readings = await context.Meters.Where(row => meterIds.Contains(row.Id))
            .Select(row => context.CountingReadings().Where(reading => reading.MeterId == row.Id && reading.Origin == null)
                .OrderByDescending(reading => reading.ObservedAt).ThenByDescending(reading => reading.Id).FirstOrDefault())
            .ToListAsync(cancellationToken);
        var sampleOf = samples.OfType<Sample>().ToDictionary(row => row.ChannelId);
        var readingOf = readings.OfType<MeterReading>().ToDictionary(row => row.MeterId, row => row.Value);
        var items = await channels.ReadItemsAsync(rows, cancellationToken);
        return
        [
            .. rows.Zip(items, (row, item) =>
                row.Source is ChannelSource.Manual
                    ? new SignalChannel(
                        item, readingOf.TryGetValue(row.MeterId, out var value) ? value : null, item.Meter.Unit,
                        LastQuality: null)
                    : new SignalChannel(
                        item, sampleOf.GetValueOrDefault(row.Id)?.Value, row.Unit,
                        sampleOf.GetValueOrDefault(row.Id)?.Quality)),
        ];
    }
}
