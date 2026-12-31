using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Reliability;
using ProteoFM.Modules.Telemetry;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Machines;

/// <param name="Id">The code.</param>
/// <param name="SourceSystem">The system that sends it.</param>
/// <param name="Code">The code in this system.</param>
/// <param name="Meaning">What it means, or null as long as nobody named it.</param>
/// <param name="IsDowntime">True when an alarm with this code is a confirmed downtime.</param>
/// <param name="WorkType">The kind of the follow-up work.</param>
/// <param name="Category">The category of the follow-up work.</param>
/// <param name="Priority">The priority of the follow-up work.</param>
/// <param name="ChangedByName">Who decided last, or null when nobody did or the person is not a member any more.</param>
/// <param name="CreatedAt">When it came for the first time.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record MachineCodeItem(
    Guid Id, string SourceSystem, string Code, string? Meaning, bool IsDowntime, WorkTypeReference? WorkType,
    NamedReference? Category, WorkPriority? Priority, string? ChangedByName, DateTimeOffset CreatedAt, int Version);

/// <param name="Id">The device.</param>
/// <param name="SourceSystem">The system that sends its messages.</param>
/// <param name="Key">What this system calls the machine.</param>
/// <param name="Asset">The asset that it is.</param>
/// <param name="FacilityId">Where the asset stands now.</param>
/// <param name="IsActive">False when its messages are not taken any more.</param>
/// <param name="CreatedAt">When it was added.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record MachineDeviceItem(
    Guid Id, string SourceSystem, string Key, AssetReference Asset, Guid FacilityId, bool IsActive,
    DateTimeOffset CreatedAt, int Version);

/// <param name="Id">The message.</param>
/// <param name="MessageId">What the system calls it.</param>
/// <param name="SourceSystem">The system that sent it.</param>
/// <param name="Device">What the system calls the machine.</param>
/// <param name="Asset">The asset that it is.</param>
/// <param name="FacilityId">Where the asset stands now.</param>
/// <param name="Code">The code in this system.</param>
/// <param name="Meaning">What the code means, or null as long as nobody named it.</param>
/// <param name="Kind">What the machine says that it is.</param>
/// <param name="State">Whether it began or ended.</param>
/// <param name="OccurredAt">The time of the machine.</param>
/// <param name="ReceivedAt">When it came.</param>
/// <param name="AlarmId">The alarm that it belongs to.</param>
/// <param name="Review">Why a person has to look at it, or null.</param>
/// <param name="ReviewedByName">Who looked at it.</param>
/// <param name="ReviewedAt">When that was.</param>
/// <param name="ReviewNote">What the person found out.</param>
/// <param name="Version">Has to come back with the review.</param>
public sealed record MachineEventItem(
    Guid Id, string MessageId, string SourceSystem, string Device, AssetReference Asset, Guid FacilityId, string Code,
    string? Meaning, MachineEventKind Kind, MachineEventState State, DateTimeOffset OccurredAt, DateTimeOffset ReceivedAt,
    Guid? AlarmId, MachineReview? Review, string? ReviewedByName, DateTimeOffset? ReviewedAt, string? ReviewNote,
    int Version);

/// <param name="FacilityId">Only this site.</param>
/// <param name="AssetId">Only this asset.</param>
/// <param name="NeedsReview">True shows only what waits for a person, false only the rest.</param>
public sealed record MachineEventFilter(Guid? FacilityId, Guid? AssetId, bool? NeedsReview);

/// <param name="Id">The alarm.</param>
/// <param name="SourceSystem">The system that sent it.</param>
/// <param name="Device">What the system calls the machine.</param>
/// <param name="Code">The code in this system.</param>
/// <param name="Meaning">What the code means, or null as long as nobody named it.</param>
/// <param name="Kind">What the machine says that it is.</param>
/// <param name="OpenedAt">When it began, by the clock of the machine.</param>
/// <param name="EndedAt">When it ended, or null while it is open.</param>
/// <param name="DowntimeId">The downtime that it belongs to.</param>
/// <param name="Work">The follow-up work, or null when there is none that the reader may see.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record MachineAlarmItem(
    Guid Id, string SourceSystem, string Device, string Code, string? Meaning, MachineEventKind Kind,
    DateTimeOffset OpenedAt, DateTimeOffset? EndedAt, Guid? DowntimeId, DowntimeWork? Work, int Version);

/// <param name="Channel">The channel with its last time, and whether it is silent or a submeter.</param>
/// <param name="LastValue">The last value, or null when there is none.</param>
/// <param name="Unit">The unit of this value. One that a person read has the unit of the meter.</param>
/// <param name="LastQuality">The quality of this value, or null for one that a person read.</param>
public sealed record SignalChannel(ChannelItem Channel, decimal? LastValue, string Unit, SampleQuality? LastQuality);

/// <param name="Channels">The channels in use.</param>
/// <param name="Submeters">What each submeter of the asset counted in the last 7 days.</param>
/// <param name="OpenAlarms">The open events of the machine, the latest first, at most 100.</param>
/// <param name="OpenAlarmCount">How many are open altogether.</param>
public sealed record AssetSignals(
    IReadOnlyList<SignalChannel> Channels, IReadOnlyList<SubmeterUse> Submeters, IReadOnlyList<MachineAlarmItem> OpenAlarms,
    int OpenAlarmCount);
