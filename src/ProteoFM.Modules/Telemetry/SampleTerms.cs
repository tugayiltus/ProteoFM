using System.Text.Json.Serialization;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Telemetry;

/// <summary>A batch of values, of one or more channels.</summary>
/// <param name="Samples">From 1 to 500 values.</param>
public sealed record NewSamples([property: JsonRequired] IReadOnlyList<NewSample> Samples)
{
    internal const int Most = 500;

    internal void Check()
    {
        if (Samples is not { Count: > 0 and <= Most }
            || Samples.Any(row => row is null || row.Channel is null || row.Unit is null))
        {
            throw FieldChecks.NotSupported("samples");
        }
    }
}

/// <param name="Channel">What the system calls the channel.</param>
/// <param name="ObservedAt">When the value was true. It is kept to a microsecond.</param>
/// <param name="Value">The value, or the state of the counter.</param>
/// <param name="Unit">The unit of the channel. It is never converted here, so a mistake is noticed.</param>
/// <param name="Quality">What the sender says about the value.</param>
public sealed record NewSample(
    [property: JsonRequired] string Channel, [property: JsonRequired] DateTimeOffset ObservedAt,
    [property: JsonRequired] decimal Value, [property: JsonRequired] string Unit,
    [property: JsonRequired] SampleQuality Quality);

/// <summary>What became of a sample.</summary>
public enum SampleOutcome
{
    /// <summary>It is new and was kept.</summary>
    Stored,

    /// <summary>The same sample is there already. It counts once.</summary>
    Repeated,

    /// <summary>The channel has another value or quality for this time. The first one stays.</summary>
    Conflict,

    /// <summary>It was not taken. The reason says why.</summary>
    Refused,
}

public enum SampleRefusal
{
    /// <summary>
    /// The system has no channel in use with this key at a site of the connection, or its sensor was at no machine at the
    /// time of the sample.
    /// </summary>
    UnknownChannel,

    WrongUnit,

    /// <summary>The value has too many digits, does not fit the meter, or a counter is below zero.</summary>
    OutOfRange,

    Future,

    TooOld,
}

/// <param name="Index">The place in the batch, from 0.</param>
/// <param name="Channel">What the system calls the channel.</param>
/// <param name="ObservedAt">The time as it is kept.</param>
/// <param name="Outcome">What became of it.</param>
/// <param name="Reason">Why it was refused.</param>
/// <param name="MeterValue">The value in the unit of the meter. Empty when it was refused.</param>
/// <param name="MeterUnit">The unit of the meter.</param>
public sealed record SampleResult(
    int Index, string Channel, DateTimeOffset ObservedAt, SampleOutcome Outcome, SampleRefusal? Reason,
    decimal? MeterValue, string? MeterUnit);

/// <param name="Stored">How many are new.</param>
/// <param name="Repeated">How many were there already.</param>
/// <param name="Conflicts">How many differ from a sample of the same time.</param>
/// <param name="Refused">How many were not taken.</param>
/// <param name="Items">Every sample, in the order of the batch.</param>
public sealed record SampleAnswer(
    int Stored, int Repeated, int Conflicts, int Refused, IReadOnlyList<SampleResult> Items);
