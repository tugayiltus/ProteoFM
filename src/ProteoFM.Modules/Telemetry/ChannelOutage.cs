using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Telemetry;

/// <summary>
/// A time in which the values of a channel stopped coming. It is an event of the connection: it opens no downtime, and the
/// counter of the machine goes on where it was (ADR-0087). A channel has at most one that is open.
/// </summary>
public sealed class ChannelOutage : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ChannelId { get; init; }

    public required DateTimeOffset LastSampleAt { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }

    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Stays empty when the channel went out of use before a value came.</summary>
    public DateTimeOffset? NextSampleAt { get; set; }
}
