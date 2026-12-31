using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Reliability;

/// <summary>What an observation is about. An asset has at most one open observation of each kind.</summary>
public enum RiskKind
{
    /// <summary>The values of a sensor are far from what they usually are.</summary>
    ChannelAnomaly,

    /// <summary>The asset fails more often than before.</summary>
    FailureTrend,
}

/// <summary>How much a result can be relied on. It is a word, never a number, and says nothing about a probability.</summary>
public enum RiskConfidence
{
    /// <summary>There is too little data. No result is given.</summary>
    Insufficient,
    Low,
    Medium,
    High,
}

/// <summary>Why the confidence is what it is.</summary>
public enum RiskReason
{
    /// <summary>No sensor of the asset sends values that can be compared.</summary>
    NoSensor,

    /// <summary>A sensor sent too few values. What it did not send is unknown, never normal.</summary>
    SensorGap,

    /// <summary>The records of the asset do not go back far enough.</summary>
    ShortHistory,

    /// <summary>The asset had too few failures to see a trend.</summary>
    FewFailures,

    SmallSample,
    FairSample,
    LargeSample,
}

/// <summary>One thing that the result rests on.</summary>
public enum RiskFactorKind
{
    /// <summary>The mean of the last day beside the usual mean.</summary>
    MeanOfSensor,

    /// <summary>The hours of the last day without a value.</summary>
    HoursWithoutValues,

    /// <summary>The failures of the recent period beside what the time before lets expect.</summary>
    Failures,

    /// <summary>The unplanned downtimes among the failures.</summary>
    UnplannedDowntimes,

    /// <summary>The repairs among the failures.</summary>
    Repairs,
}

/// <summary>What a person should do about it.</summary>
public enum RiskAction
{
    InspectAsset,
    ReviewMaintenance,
}

public enum RiskSourceKind
{
    Channel,
    Downtime,
    WorkOrder,
}

/// <param name="Kind">What the value is.</param>
/// <param name="Value">The value of the period.</param>
/// <param name="Usual">What the time before lets expect, or null when there is nothing to compare.</param>
/// <param name="Unit">The unit of a sensor, or null for a count.</param>
/// <param name="From">The start of the period.</param>
/// <param name="Until">Its end.</param>
/// <param name="SourceId">The sensor that it is about, or null.</param>
public sealed record RiskFactor(
    RiskFactorKind Kind, decimal Value, decimal? Usual, string? Unit, DateTimeOffset From, DateTimeOffset Until,
    Guid? SourceId);

/// <param name="Kind">The kind of record.</param>
/// <param name="Id">The record that was counted.</param>
public sealed record RiskSource(RiskSourceKind Kind, Guid Id);

/// <summary>
/// A sign that an asset needs attention, made by the worker with a written method (ADR-0084). It changes nothing by itself.
/// </summary>
public sealed class AssetRisk : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required RiskKind Kind { get; init; }

    /// <summary>The name of the method, so that an old result can be explained after the method changed.</summary>
    public required string Method { get; set; }

    public required int MethodVersion { get; set; }

    public required RiskConfidence Confidence { get; set; }

    public required RiskReason Reason { get; set; }

    /// <summary>How many days ahead the sign is about.</summary>
    public required int HorizonDays { get; set; }

    public required RiskAction Action { get; set; }

    public required List<RiskFactor> Factors { get; set; }

    public required List<RiskSource> Sources { get; set; }

    /// <summary>
    /// Whether repairs were counted. Then only whoever may see all repairs of the site sees the observation, because
    /// their number would give away hidden work.
    /// </summary>
    public required bool CountsWork { get; set; }

    public required DateTimeOffset ObservedAt { get; init; }

    /// <summary>When the worker looked at it last.</summary>
    public required DateTimeOffset CheckedAt { get; set; }

    /// <summary>When enough data showed that the sign is over. Missing data never ends it.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>When the worker looked at an asset last, also when it found nothing.</summary>
public sealed class AssetRiskCheck : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required DateTimeOffset CheckedAt { get; set; }
}
