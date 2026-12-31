using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Telemetry;

/// <summary>Shows the channels to people who see the asset or the location of the meter.</summary>
public sealed class ChannelReader(
    ProteoDbContext context, OrganizationAccess access, MeterReader meters, MeasurementReader measurements,
    MaintenanceNames names, TimeProvider clock)
{
    /// <summary>The units that a channel can have. The meter needs one of the same quantity.</summary>
    public static IReadOnlyList<QuantityUnits> Units => SampleUnits.All;

    public Task<Page<ChannelItem>> ListAsync(
        ActiveSession active, ChannelFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var seen = Meters(scope, filter.FacilityId);
            var matches = context.Channels.AsNoTracking().Where(row => seen.Any(meter => meter.Id == row.MeterId
                && (filter.AssetId == null || meter.AssetId == filter.AssetId)
                && (filter.MeterId == null || meter.Id == filter.MeterId)));
            var rows = await matches.OrderByDescending(row => row.IsActive).ThenBy(row => row.Name).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ChannelItem>(await ReadItemsAsync(rows, token), await matches.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ChannelDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ViewAssets,
            async (scope, token) => await DescribeAsync(scope, await FindAsync(scope, id, token), token), cancellationToken);

    /// <summary>The times in which the values of a channel stopped coming, the newest first.</summary>
    public Task<Page<ConnectionEvent>> ListConnectionEventsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var channel = await FindAsync(scope, id, token);
            var matches = context.ChannelOutages.AsNoTracking().Where(row => row.ChannelId == channel.Id);
            var rows = await matches.OrderByDescending(row => row.OpenedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ConnectionEvent>(
                rows.ConvertAll(row => new ConnectionEvent(
                    row.Id, row.LastSampleAt, row.OpenedAt, row.EndedAt, row.NextSampleAt)),
                await matches.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The meters and the measurements whose asset or location stands in a site of the person now.</summary>
    internal IQueryable<Meter> Meters(AccessScope scope, Guid? facilityId = null)
    {
        var plain = meters.Within(scope, facilityId);
        var limited = measurements.Within(scope, facilityId);
        return context.Meters.AsNoTracking().Where(row =>
            plain.Any(meter => meter.Id == row.Id) || limited.Any(meter => meter.Id == row.Id));
    }

    internal async Task<Channel> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var seen = Meters(scope);
        return await context.Channels.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id && seen.Any(meter => meter.Id == row.MeterId), cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
    }

    internal async Task<ChannelDetails> DescribeAsync(
        AccessScope scope, Channel channel, CancellationToken cancellationToken)
    {
        var item = (await ReadItemsAsync([channel], cancellationToken))[0];
        var choices = await (
            from choice in context.ChannelChoices.AsNoTracking()
            join chosen in context.Channels on choice.ChannelId equals chosen.Id
            where choice.MeterId == channel.MeterId
            orderby choice.ValidFrom descending, choice.Id descending
            select new { choice.ChannelId, chosen.Name, choice.ValidFrom, choice.ChosenBy, choice.Reason })
            .ToListAsync(cancellationToken);
        var (placed, hides) = await ReadPlacementsAsync(scope, channel, cancellationToken);
        var places = await ReadMetersAsync([.. placed.Select(row => row.MeterId).Distinct()], cancellationToken);
        var users = await names.ReadUsersAsync(
            choices.Select(row => (Guid?)row.ChosenBy).Concat(placed.Select(row => row.RemovedBy)), cancellationToken);
        return new ChannelDetails(
            item, channel.Version, item.Counts && await NeedsResetAsync(channel, cancellationToken),
            choices.ConvertAll(row => new ChannelChoiceItem(
                row.ChannelId, row.Name, row.ValidFrom, users.GetValueOrDefault(row.ChosenBy), row.Reason)),
            placed.ConvertAll(row => new SensorPlacement(
                row.Id, places[row.MeterId].Meter, row.InstalledAt, row.RemovedAt,
                row.RemovedBy is { } person ? users.GetValueOrDefault(person) : null, row.RemovalReason)),
            hides);
    }

    /// <summary>
    /// The machines of the sensor, the present one first. One at a site that the person does not see is left out, and the
    /// person learns that the list is not complete.
    /// </summary>
    private async Task<(List<Channel> Rows, bool Hides)> ReadPlacementsAsync(
        AccessScope scope, Channel channel, CancellationToken cancellationToken)
    {
        if (channel.Source is ChannelSource.Manual)
        {
            return ([], false);
        }

        var seen = Meters(scope);
        var all = context.Channels.AsNoTracking()
            .Where(row => row.SourceSystem == channel.SourceSystem && row.Key == channel.Key);
        var rows = await all.Where(row => seen.Any(meter => meter.Id == row.MeterId)).ToListAsync(cancellationToken);
        return (
            [.. rows.OrderByDescending(row => row.InstalledAt ?? DateTimeOffset.MinValue).ThenBy(row => row.Id)],
            await all.CountAsync(cancellationToken) > rows.Count);
    }

    internal async Task<IReadOnlyList<ChannelItem>> ReadItemsAsync(
        IReadOnlyCollection<Channel> rows, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ids = rows.Select(row => row.Id).ToList();
        var places = await ReadMetersAsync([.. rows.Select(row => row.MeterId).Distinct()], cancellationToken);
        var counting = await context.CountingChannels().Where(row => ids.Contains(row.Id)).Select(row => row.Id)
            .ToListAsync(cancellationToken);
        var readings = context.CountingReadings();
        var latest = await context.Channels.Where(row => ids.Contains(row.Id)).Select(row => new
        {
            row.Id,
            At = row.Source == ChannelSource.Manual
                ? readings.Where(reading => reading.MeterId == row.MeterId && reading.Origin == null)
                    .Max(reading => (DateTimeOffset?)reading.ObservedAt)
                : context.Samples.Where(sample => sample.ChannelId == row.Id)
                    .Max(sample => (DateTimeOffset?)sample.ObservedAt)

                    // The old samples are sums. One without a value that counts knows only its quarter of an hour.
                    ?? context.SampleSums.Where(sum => sum.ChannelId == row.Id)
                        .Max(sum => (DateTimeOffset?)(sum.LastAt ?? sum.StartAt)),
        }).ToDictionaryAsync(row => row.Id, row => row.At, cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var (meter, intervalDays) = places[row.MeterId];
                var last = latest[row.Id];
                return new ChannelItem(
                    row.Id, row.Name, meter, row.Quantity, row.Unit, row.Source, row.SourceSystem, row.Key,
                    row.ExpectedSeconds, row.IsSubmeter, row.IsActive, counting.Contains(row.Id), last,
                    row.IsActive && (last is null || now - last > row.LongestPause(intervalDays)));
            }),
        ];
    }

    internal async Task<Dictionary<Guid, (ChannelMeter Meter, int IntervalDays)>> ReadMetersAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var rows = await context.Meters.AsNoTracking().Where(row => ids.Contains(row.Id)).Select(row => new
        {
            Meter = row,
            IsMeasurement = context.MeasurementDefinitions.Any(definition => definition.MeterId == row.Id),
        }).ToListAsync(cancellationToken);
        var assets = await names.ReadAssetsAsync(
            [.. rows.Select(row => row.Meter.AssetId).OfType<Guid>().Distinct()], cancellationToken);
        var locationIds = rows.Select(row => row.Meter.LocationId).OfType<Guid>().ToList();
        var locations = await context.Locations.AsNoTracking().Where(row => locationIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        return rows.ToDictionary(row => row.Meter.Id, row =>
        {
            var meter = row.Meter;
            var asset = meter.AssetId is { } assetId ? assets[assetId] : null;
            var location = meter.LocationId is { } locationId ? locations[locationId] : null;
            return (
                new ChannelMeter(
                    meter.Id, meter.Name, meter.Unit, meter.Kind, row.IsMeasurement, asset?.Reference,
                    location is null ? null : new NamedReference(location.Id, location.Name),
                    asset?.FacilityId ?? location!.FacilityId),
                meter.IntervalDays);
        });
    }

    /// <summary>A counter that shows less than before was replaced or started again. Only a planner can say so.</summary>
    private async Task<bool> NeedsResetAsync(Channel channel, CancellationToken cancellationToken)
    {
        var meter = await context.Meters.AsNoTracking().SingleAsync(row => row.Id == channel.MeterId, cancellationToken);
        if (meter.Kind is not MeterKind.Counter
            || await context.FindPresentAsync(meter, cancellationToken) is not { } present
            || await context.Samples.AsNoTracking()
                .Where(row => row.ChannelId == channel.Id && row.Quality != SampleQuality.Bad)
                .OrderByDescending(row => row.ObservedAt).FirstOrDefaultAsync(cancellationToken) is not { } newest)
        {
            return false;
        }

        return newest.ObservedAt > present.ObservedAt
            && SampleUnits.Of(channel, meter.Unit).ForMeter(newest.Value) < present.Value;
    }
}
