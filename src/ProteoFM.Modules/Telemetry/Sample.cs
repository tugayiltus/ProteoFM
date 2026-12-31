using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Telemetry;

/// <summary>The digits that a sample keeps. A sensor sends more decimals than a meter shows.</summary>
internal static class SampleValues
{
    internal const int Digits = 22;
    internal const int Decimals = 8;
    private const decimal Largest = 99_999_999_999_999m;

    public static bool CanBeStored(decimal value) =>
        Math.Abs(value) <= Largest && decimal.Round(value, Decimals) == value;
}

/// <summary>What the sender says about a value.</summary>
public enum SampleQuality
{
    Good,

    /// <summary>It counts, and every sum tells how many of its values are uncertain.</summary>
    Uncertain,

    /// <summary>It is kept and shown. It never counts for use, a limit or the trend.</summary>
    Bad,
}

/// <summary>
/// One value of a channel. A channel has one value for each moment, so the same sample that comes again is the same row
/// (ADR-0079).
/// </summary>
public sealed class Sample : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ChannelId { get; init; }

    public required DateTimeOffset ObservedAt { get; init; }

    /// <summary>As it was sent, in the unit of the channel.</summary>
    public required decimal Value { get; init; }

    public required SampleQuality Quality { get; init; }

    public required DateTimeOffset ReceivedAt { get; init; }
}

/// <summary>
/// The samples of a quarter of an hour, once they are too old to be kept one by one. Hours and days of every time zone begin
/// with such a quarter. Values are in the unit of the channel.
/// </summary>
public sealed class SampleSum : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ChannelId { get; init; }

    public required DateTimeOffset StartAt { get; init; }

    /// <summary>The number of resets of the counter before it.</summary>
    public required int Epoch { get; init; }

    /// <summary>The first sample that counts. Empty when none does.</summary>
    public DateTimeOffset? FirstAt { get; init; }

    public decimal? FirstValue { get; init; }

    public DateTimeOffset? LastAt { get; init; }

    public decimal? LastValue { get; init; }

    /// <summary>The use between samples without a gap between them.</summary>
    public required decimal Used { get; init; }

    /// <summary>What the counter went on during gaps.</summary>
    public required decimal UsedInGaps { get; init; }

    public required double GapSeconds { get; init; }

    public decimal? Lowest { get; init; }

    public decimal? Highest { get; init; }

    /// <summary>All values that count, added up, for the average.</summary>
    public required decimal Total { get; init; }

    public required long Good { get; init; }

    public required long Uncertain { get; init; }

    public required long Bad { get; init; }

    /// <summary>Values of a counter that lay under an earlier one. They count for nothing.</summary>
    public required long Lower { get; init; }
}
