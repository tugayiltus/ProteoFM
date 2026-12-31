using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Telemetry;

/// <summary>How the values of a channel reach us. People choose it when they set the channel up.</summary>
public enum ChannelSource
{
    /// <summary>The machine sends them itself.</summary>
    Machine,

    /// <summary>A gateway or a building management system sends them for the machine.</summary>
    Gateway,

    /// <summary>People read the meter. The values are the readings that the meter has already.</summary>
    Manual,
}

/// <summary>
/// One stream of values for a meter or a measurement. The asset, the place and the site are those of the meter. Values only
/// come in: a channel has nothing with which a machine could be told to do something (ADR-0079). A channel is also the time
/// that a sensor spent at one machine: the same sensor at the next machine is a new channel with the same key (ADR-0087).
/// </summary>
public sealed class Channel : ITenantOwned
{
    internal const string Subject = "channel";

    /// <summary>Between two samples may lie one and a half of the expected interval. A longer time is a gap.</summary>
    internal const double Tolerance = 1.5;

    /// <summary>
    /// The moment of a channel of which only is known that it was off when its sensor left. It lies before every value that
    /// is taken.
    /// </summary>
    private static readonly DateTimeOffset OffForAllTimes = DateTimeOffset.UnixEpoch;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    public required string Name { get; set; }

    public required Quantity Quantity { get; init; }

    /// <summary>The unit in which the values come. They are kept in it.</summary>
    public required string Unit { get; init; }

    public required ChannelSource Source { get; init; }

    /// <summary>The system of the connection that sends the values. Empty for readings by hand.</summary>
    public string? SourceSystem { get; init; }

    /// <summary>What that system calls the channel. Empty for readings by hand.</summary>
    public string? Key { get; init; }

    /// <summary>The time between two values. For readings by hand the interval of the meter counts.</summary>
    public int? ExpectedSeconds { get; set; }

    /// <summary>Another meter counts this use too, so the sum of the site leaves it out.</summary>
    public bool IsSubmeter { get; set; }

    public bool IsActive { get; private set; } = true;

    public int Version { get; set; } = 1;

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>From when the sensor is at this machine. Empty when it was there from the beginning.</summary>
    public DateTimeOffset? InstalledAt { get; init; }

    /// <summary>When the sensor left this machine. It never comes back to this channel.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    /// <summary>Set exactly when the sensor left.</summary>
    public Guid? RemovedBy { get; private set; }

    /// <summary>Set exactly when the sensor left.</summary>
    public string? RemovalReason { get; private set; }

    /// <summary>
    /// When somebody turned the channel off. Empty while it is on, and for a sensor that was on until it left. A removal does
    /// not change it, because a channel takes nothing of the time in which it was off.
    /// </summary>
    public DateTimeOffset? DeactivatedAt { get; private set; }

    /// <summary>When somebody turned the channel on again. Empty when it was never off.</summary>
    public DateTimeOffset? ReactivatedAt { get; private set; }

    /// <summary>From when the channel measured nothing more. Empty while it is on, and when nobody knows the moment.</summary>
    internal DateTimeOffset? EndsAt =>
        DeactivatedAt is { } off && off != OffForAllTimes && !(off > RemovedAt) ? off : RemovedAt;

    internal void Turn(bool isActive, DateTimeOffset now)
    {
        if (isActive != IsActive)
        {
            IsActive = isActive;
            DeactivatedAt = isActive ? null : now;
            ReactivatedAt = isActive ? now : ReactivatedAt;
        }
    }

    internal void Remove(DateTimeOffset removedAt, Guid removedBy, string reason)
    {
        if (!IsActive)
        {
            DeactivatedAt ??= OffForAllTimes;
        }

        (RemovedAt, RemovedBy, RemovalReason, IsActive) = (removedAt, removedBy, reason, false);
    }

    /// <summary>
    /// Whether a value of a moment belongs to this machine. A late value of the time before the removal still does, but none
    /// of the time in which the channel was off.
    /// </summary>
    internal bool TakesAt(DateTimeOffset at) =>
        (IsActive || RemovedAt is not null) && !(at < InstalledAt) && !(at >= DeactivatedAt) && !(at >= RemovedAt);

    /// <summary>The longest time between two values that is no gap.</summary>
    /// <param name="intervalDays">The days between two readings of the meter by hand.</param>
    internal TimeSpan LongestPause(int intervalDays) =>
        (ExpectedSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromDays(intervalDays)) * Tolerance;
}

/// <summary>
/// From when a channel is the one that counts for its meter. Rows are only added, so the history names who chose what and
/// why. The first channel of a meter counts without a decision.
/// </summary>
public sealed class ChannelChoice : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    public required Guid ChannelId { get; init; }

    public required DateTimeOffset ValidFrom { get; init; }

    public required Guid ChosenBy { get; init; }

    /// <summary>Empty only for the first channel.</summary>
    public string? Reason { get; init; }
}
