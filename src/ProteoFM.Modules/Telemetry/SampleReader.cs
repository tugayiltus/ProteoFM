using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Telemetry;

/// <param name="ObservedAt">When the value was true.</param>
/// <param name="ReceivedAt">When it came.</param>
/// <param name="Value">The value in the unit of the channel, as it came.</param>
/// <param name="MeterValue">The same in the unit of the meter.</param>
/// <param name="Quality">A bad one never counts for use, a limit or a trend.</param>
public sealed record ChannelSample(
    DateTimeOffset ObservedAt, DateTimeOffset ReceivedAt, decimal Value, decimal MeterValue, SampleQuality Quality);

/// <summary>Shows the single samples of a channel, also the bad ones, until they are summed.</summary>
public sealed class SampleReader(ProteoDbContext context, OrganizationAccess access, ChannelReader channels)
{
    /// <summary>The newest one first. A channel that is read by hand has none: its values are readings of the meter.</summary>
    public Task<Page<ChannelSample>> ListAsync(
        ActiveSession active, Guid channelId, SampleQuality? quality, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var channel = await channels.FindAsync(scope, channelId, token);
            var unit = await context.Meters.Where(row => row.Id == channel.MeterId).Select(row => row.Unit).SingleAsync(token);
            var conversion = SampleUnits.Of(channel, unit);
            var matches = context.Samples.AsNoTracking()
                .Where(row => row.ChannelId == channelId && (quality == null || row.Quality == quality));
            var rows = await matches.OrderByDescending(row => row.ObservedAt)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ChannelSample>(
                rows.ConvertAll(row => new ChannelSample(
                    row.ObservedAt, row.ReceivedAt, row.Value, conversion.ForMeter(row.Value), row.Quality)),
                await matches.CountAsync(token));
        }, cancellationToken);
    }
}
