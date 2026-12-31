using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Integrations;

namespace ProteoFM.Modules.Telemetry;

/// <summary>Whether the values of a channel can come, and the first reason why not.</summary>
public enum ChannelConnectionState
{
    /// <summary>People read the meter, so there is no connection.</summary>
    ByHand,

    /// <summary>The channel is out of use, so its samples are refused.</summary>
    OutOfUse,

    /// <summary>The system has no connection with a valid key.</summary>
    NoConnection,

    /// <summary>The key of the system may not send values.</summary>
    MissingScope,

    /// <summary>The key of the system is not for this site.</summary>
    MissingSite,

    /// <summary>Everything is ready, but no sample came yet.</summary>
    NoSample,

    /// <summary>The last sample is older than the expected interval allows.</summary>
    Silent,

    Working,
}

/// <param name="State">Whether values can come.</param>
/// <param name="LastSampleAt">The time of the newest value.</param>
/// <param name="LastReceivedAt">When a value came last.</param>
public sealed record ChannelConnection(
    ChannelConnectionState State, DateTimeOffset? LastSampleAt, DateTimeOffset? LastReceivedAt);

/// <summary>
/// For the person who sets up a channel: reads whether its connection works, and what would become of sample data. Neither
/// one changes something or calls another system (A25).
/// </summary>
public sealed class ChannelCheckService(
    ProteoDbContext context, OrganizationAccess access, ChannelReader channels, SampleIntake intake, TimeProvider clock)
{
    public Task<ChannelConnection> TestAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var channel = await channels.FindAsync(scope, id, token);
            var item = (await channels.ReadItemsAsync([channel], token))[0];
            var received = await context.Samples.Where(row => row.ChannelId == id)
                .OrderByDescending(row => row.ObservedAt).Select(row => (DateTimeOffset?)row.ReceivedAt)
                .FirstOrDefaultAsync(token);
            return new ChannelConnection(await FindStateAsync(channel, item, token), item.LastSampleAt, received);
        }, cancellationToken);

    /// <summary>
    /// Takes the batch that the system would send. Samples of other channels are answered as unknown, so one channel is
    /// checked at a time.
    /// </summary>
    public Task<SampleAnswer> CheckAsync(
        ActiveSession active, Guid id, NewSamples request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            request.Check();
            var channel = await channels.FindAsync(scope, id, token);
            var known = new Dictionary<string, KnownChannel>(StringComparer.Ordinal);
            if (channel is { IsActive: true, Key: { } key })
            {
                var meters = await channels.ReadMetersAsync([channel.MeterId], token);
                known.Add(key, new KnownChannel(channel, meters[channel.MeterId].Meter));
            }

            return (await intake.JudgeAsync(known, request, token)).Answer;
        }, cancellationToken);
    }

    private async Task<ChannelConnectionState> FindStateAsync(
        Channel channel, ChannelItem item, CancellationToken cancellationToken)
    {
        if (channel.Source is ChannelSource.Manual)
        {
            return ChannelConnectionState.ByHand;
        }

        if (!channel.IsActive)
        {
            return ChannelConnectionState.OutOfUse;
        }

        // A system has one connection that is not revoked.
        var connector = await context.Connectors.AsNoTracking()
            .SingleOrDefaultAsync(row => row.SourceSystem == channel.SourceSystem && row.RevokedAt == null, cancellationToken);
        if (connector is null || !connector.IsOpenAt(clock.GetUtcNow()))
        {
            return ChannelConnectionState.NoConnection;
        }

        if (!connector.Has(IntegrationScope.SendSamples))
        {
            return ChannelConnectionState.MissingScope;
        }

        if (!connector.FacilityIds.Contains(item.Meter.FacilityId))
        {
            return ChannelConnectionState.MissingSite;
        }

        return item.LastSampleAt is null ? ChannelConnectionState.NoSample
            : item.IsSilent ? ChannelConnectionState.Silent : ChannelConnectionState.Working;
    }
}
