using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Telemetry;

/// <param name="FacilityId">Only channels at this site.</param>
/// <param name="AssetId">Only channels of this asset.</param>
/// <param name="MeterId">Only channels of this meter or measurement.</param>
public sealed record ChannelFilter(Guid? FacilityId, Guid? AssetId, Guid? MeterId);

/// <param name="Id">The meter or the measurement.</param>
/// <param name="Name">Its name.</param>
/// <param name="Unit">The unit of its values. All sums are in it.</param>
/// <param name="Kind">A counter or a gauge.</param>
/// <param name="IsMeasurement">It has limits and stands under the measurements.</param>
/// <param name="Asset">What is measured, or empty when it is a location.</param>
/// <param name="Location">What is measured, or empty when it is an asset.</param>
/// <param name="FacilityId">The site where it stands now.</param>
public sealed record ChannelMeter(
    Guid Id, string Name, string Unit, MeterKind Kind, bool IsMeasurement, AssetReference? Asset, NamedReference? Location,
    Guid FacilityId);

/// <param name="Id">The channel.</param>
/// <param name="Name">What people call it.</param>
/// <param name="Meter">What it gives values for.</param>
/// <param name="Quantity">What is measured.</param>
/// <param name="Unit">The unit in which the values come.</param>
/// <param name="Source">Whether the machine, a gateway or a person gives the values.</param>
/// <param name="SourceSystem">The system that sends them. Empty for readings by hand.</param>
/// <param name="Key">What that system calls the channel. Empty for readings by hand.</param>
/// <param name="ExpectedSeconds">The time between two values. Empty for readings by hand.</param>
/// <param name="IsSubmeter">Another meter of the site counts this use too.</param>
/// <param name="IsActive">False when it takes no values.</param>
/// <param name="Counts">Its values count for the meter. Any other channel of the meter is only for comparison.</param>
/// <param name="LastSampleAt">The time of the newest value.</param>
/// <param name="IsSilent">It is in use, and the next value is overdue.</param>
public sealed record ChannelItem(
    Guid Id, string Name, ChannelMeter Meter, Quantity Quantity, string Unit, ChannelSource Source, string? SourceSystem,
    string? Key, int? ExpectedSeconds, bool IsSubmeter, bool IsActive, bool Counts, DateTimeOffset? LastSampleAt,
    bool IsSilent);

/// <param name="ChannelId">The channel that counted from then on.</param>
/// <param name="ChannelName">Its name now.</param>
/// <param name="ValidFrom">From when.</param>
/// <param name="ChosenBy">Who chose it.</param>
/// <param name="Reason">Why. Empty for the first channel, which counts without a decision.</param>
public sealed record ChannelChoiceItem(
    Guid ChannelId, string ChannelName, DateTimeOffset ValidFrom, string? ChosenBy, string? Reason);

/// <param name="ChannelId">The channel that holds what the sensor measured there.</param>
/// <param name="Meter">What it measured, with the machine.</param>
/// <param name="InstalledAt">From when. Empty when it was there from the beginning.</param>
/// <param name="RemovedAt">Until when. Empty while it is there.</param>
/// <param name="RemovedBy">Who recorded that it left.</param>
/// <param name="Reason">Why it left.</param>
public sealed record SensorPlacement(
    Guid ChannelId, ChannelMeter Meter, DateTimeOffset? InstalledAt, DateTimeOffset? RemovedAt, string? RemovedBy,
    string? Reason);

/// <summary>A time in which the values of a channel did not come. It says nothing about the machine.</summary>
/// <param name="Id">The event.</param>
/// <param name="LastSampleAt">The time of the last value before it.</param>
/// <param name="OpenedAt">When the silence was noticed.</param>
/// <param name="EndedAt">When it was over. Empty while no value comes.</param>
/// <param name="NextSampleAt">The time of the first value after it. Empty when the channel went out of use instead.</param>
public sealed record ConnectionEvent(
    Guid Id, DateTimeOffset LastSampleAt, DateTimeOffset OpenedAt, DateTimeOffset? EndedAt, DateTimeOffset? NextSampleAt);

/// <param name="Channel">What the list shows.</param>
/// <param name="Version">Send it back with a change.</param>
/// <param name="NeedsReset">
/// The newest value lies under the present reading of the counter. The meter takes no more values until a planner records
/// the reset there.
/// </param>
/// <param name="Choices">Which channel of the meter counted, the newest decision first.</param>
/// <param name="Placements">The machines at which the sensor was, the latest first. Empty for readings by hand.</param>
/// <param name="HidesPlacements">True when the sensor was also at a machine that the person may not see.</param>
public sealed record ChannelDetails(
    ChannelItem Channel, int Version, bool NeedsReset, IReadOnlyList<ChannelChoiceItem> Choices,
    IReadOnlyList<SensorPlacement> Placements, bool HidesPlacements);
