using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Telemetry;

/// <summary>A channel for a meter or a measurement that is there already.</summary>
/// <param name="MeterId">The meter or the measurement.</param>
/// <param name="Name">What people call the channel.</param>
/// <param name="Quantity">What is measured. The unit of the meter has to be one of it.</param>
/// <param name="Unit">The unit in which the values come.</param>
/// <param name="Source">Whether the machine, a gateway or a person gives the values.</param>
/// <param name="SourceSystem">The system of the connection that sends them. Only for a machine and a gateway.</param>
/// <param name="Key">What this system calls the channel. Only for a machine and a gateway.</param>
/// <param name="ExpectedSeconds">The time between two values. Only for a machine and a gateway.</param>
/// <param name="IsSubmeter">Another meter of the site counts this use too.</param>
/// <param name="InstalledAt">
/// From when the sensor is at this machine. Needed when it comes from another machine. Older values are refused.
/// </param>
public sealed record NewChannel(
    [property: JsonRequired] Guid MeterId, [property: JsonRequired] string Name, [property: JsonRequired] Quantity Quantity,
    [property: JsonRequired] string Unit, [property: JsonRequired] ChannelSource Source, string? SourceSystem = null,
    string? Key = null, int? ExpectedSeconds = null, bool IsSubmeter = false, DateTimeOffset? InstalledAt = null)
{
    internal void Check(DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", Name, Lengths.Name);
        errors.CheckText("unit", Unit, SampleUnits.LongestSign);
        if (Source is ChannelSource.Manual)
        {
            foreach (var (field, isGiven) in new[]
                     {
                         ("sourceSystem", SourceSystem is not null), ("key", Key is not null),
                         ("expectedSeconds", ExpectedSeconds is not null), ("installedAt", InstalledAt is not null),
                     })
            {
                if (isGiven)
                {
                    errors[field] = ["not_supported"];
                }
            }
        }
        else
        {
            errors.CheckText("sourceSystem", SourceSystem, Lengths.Code);
            errors.CheckText("key", Key, Lengths.Key);
            ChannelChange.CheckInterval(errors, ExpectedSeconds);
            if (InstalledAt > now)
            {
                errors["installedAt"] = ["invalid"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }
}

/// <param name="Version">The version that the person saw.</param>
/// <param name="Name">What people call the channel.</param>
/// <param name="ExpectedSeconds">The time between two values. Only for a machine and a gateway.</param>
/// <param name="IsSubmeter">Another meter of the site counts this use too.</param>
/// <param name="IsActive">False takes no more values. Those that are there stay.</param>
public sealed record ChannelChange(
    [property: JsonRequired] int Version, [property: JsonRequired] string Name, int? ExpectedSeconds,
    [property: JsonRequired] bool IsSubmeter, [property: JsonRequired] bool IsActive)
{
    internal const int ShortestInterval = 10;
    internal const int LongestInterval = 31 * 24 * 60 * 60;

    internal void Check(Channel channel)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", Name, Lengths.Name);
        if (channel.Source is not ChannelSource.Manual)
        {
            CheckInterval(errors, ExpectedSeconds);
        }
        else if (ExpectedSeconds is not null)
        {
            errors["expectedSeconds"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    internal static void CheckInterval(Dictionary<string, string[]> errors, int? seconds)
    {
        if (seconds is null)
        {
            errors["expectedSeconds"] = ["required"];
        }
        else if (seconds is < ShortestInterval or > LongestInterval)
        {
            errors["expectedSeconds"] = ["not_supported"];
        }
    }
}

/// <summary>Makes a channel the one that counts for its meter, from now on.</summary>
/// <param name="Version">The version of the channel that the person saw.</param>
/// <param name="Reason">Why. It stays in the history.</param>
public sealed record ChannelCount([property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <summary>The sensor of a channel left the machine. What it measured there stays there.</summary>
/// <param name="Version">The version of the channel that the person saw.</param>
/// <param name="RemovedAt">When it left. Values from this moment on belong to the next machine of the sensor.</param>
/// <param name="Reason">Why. It stays in the history.</param>
public sealed record SensorRemoval(
    [property: JsonRequired] int Version, [property: JsonRequired] DateTimeOffset RemovedAt,
    [property: JsonRequired] string Reason)
{
    internal void Check(DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", Reason, Lengths.Reason);
        if (RemovedAt > now)
        {
            errors["removedAt"] = ["invalid"];
        }

        RejectedException.ThrowIfAny(errors);
    }
}
