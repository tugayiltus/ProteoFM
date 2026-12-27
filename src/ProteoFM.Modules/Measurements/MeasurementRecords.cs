using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Measurements;

/// <summary>Which measurements a person asks for.</summary>
/// <param name="Search">Any part of the name, or of the name or code of the asset or the location.</param>
/// <param name="FacilityId">Only one site.</param>
/// <param name="TeamId">Only one responsible team.</param>
/// <param name="Kind">Only one kind, exactly as it is written.</param>
/// <param name="AssetId">Only one asset.</param>
/// <param name="LocationId">Only one location.</param>
/// <param name="WorkOrderId">Only the measurement that asked for this work, or whose alarm made it.</param>
/// <param name="IsOverdue">True for those whose next reading is late, false for the others, null for all.</param>
/// <param name="HasAlarm">True for those with an open alarm, false for the others, null for all.</param>
/// <param name="ReadFrom">Only those with a reading at this time or later.</param>
/// <param name="ReadTo">Only those with a reading before this time.</param>
public sealed record MeasurementFilter(
    string? Search, Guid? FacilityId, Guid? TeamId, string? Kind, Guid? AssetId, Guid? LocationId, Guid? WorkOrderId,
    bool? IsOverdue, bool? HasAlarm, DateTimeOffset? ReadFrom, DateTimeOffset? ReadTo);

/// <param name="Id">The building, floor or area.</param>
/// <param name="Code">Its code.</param>
/// <param name="Name">Its name.</param>
public sealed record MeasuredLocation(Guid Id, string Code, string Name);

/// <param name="Id">The measurement.</param>
/// <param name="Name">What the people call it.</param>
/// <param name="Kind">What is measured.</param>
/// <param name="Unit">The unit of every value.</param>
/// <param name="Decimals">So many decimals a value can have.</param>
/// <param name="Asset">Where it is measured. Null for a location.</param>
/// <param name="Location">Where it is measured. Null for an asset.</param>
/// <param name="FacilityId">The site.</param>
/// <param name="Team">The responsible team.</param>
/// <param name="IsActive">False when it is out of use.</param>
/// <param name="Present">The reading that was taken last. Null before the first one.</param>
/// <param name="NextReadingAt">When the next reading is due.</param>
/// <param name="IsOverdue">The next reading is late, so the present value is not up to date.</param>
/// <param name="AlarmSince">When the open alarm began. Null without one.</param>
/// <param name="WaitingReadings">So many readings wait for a planner.</param>
public sealed record MeasurementItem(
    Guid Id, string Name, string Kind, string Unit, int Decimals, AssetReference? Asset, MeasuredLocation? Location,
    Guid FacilityId, NamedReference Team, bool IsActive, MeterValue? Present, DateTimeOffset NextReadingAt, bool IsOverdue,
    DateTimeOffset? AlarmSince, int WaitingReadings);

/// <param name="Id">The version.</param>
/// <param name="Number">1 for the first one.</param>
/// <param name="ValidFrom">It counts for readings from this moment on.</param>
/// <param name="Operator">When a value is outside.</param>
/// <param name="Lower">The lower limit, if there is one.</param>
/// <param name="Upper">The upper limit, if there is one.</param>
/// <param name="MakesWork">A value outside makes corrective work.</param>
/// <param name="Title">The title of this work.</param>
/// <param name="Priority">How urgent this work is.</param>
/// <param name="CreatedBy">Who added it.</param>
/// <param name="CreatedAt">When it was added.</param>
public sealed record MeasurementLimitItem(
    Guid Id, int Number, DateTimeOffset ValidFrom, LimitOperator Operator, decimal? Lower, decimal? Upper, bool MakesWork,
    string? Title, WorkPriority? Priority, string? CreatedBy, DateTimeOffset CreatedAt);

/// <param name="Id">The alarm.</param>
/// <param name="LimitId">The version of the limits that the value broke.</param>
/// <param name="ReadingId">The first reading outside.</param>
/// <param name="Value">Its value.</param>
/// <param name="StartedAt">When it was read.</param>
/// <param name="EndingReadingId">The first reading inside again.</param>
/// <param name="EndedAt">When that one was read. Null while the alarm is open.</param>
/// <param name="Work">The corrective work, when the person sees it.</param>
public sealed record MeasurementAlarmItem(
    Guid Id, Guid LimitId, Guid ReadingId, decimal Value, DateTimeOffset StartedAt, Guid? EndingReadingId,
    DateTimeOffset? EndedAt, MeterWork? Work);

/// <param name="Measurement">What the list shows.</param>
/// <param name="Version">Send it back with a change.</param>
/// <param name="IntervalDays">So many days after a reading the next one is due.</param>
/// <param name="ReadingTitle">The title of the work that asks for a reading.</param>
/// <param name="ReadingWorkType">The type of this work.</param>
/// <param name="ReadingWork">The work that asks for a reading and has no answer yet.</param>
/// <param name="Device">The measuring device, when the person sees it.</param>
/// <param name="ReviewsInvalidDevice">Readings of a device that is not valid wait for a planner.</param>
/// <param name="Limit">The version that counts now. Null when there is none yet.</param>
/// <param name="Alarm">The open alarm.</param>
public sealed record MeasurementDetails(
    MeasurementItem Measurement, int Version, int IntervalDays, string ReadingTitle, WorkTypeReference ReadingWorkType,
    MeterWork? ReadingWork, AssetReference? Device, bool ReviewsInvalidDevice, MeasurementLimitItem? Limit,
    MeasurementAlarmItem? Alarm);

/// <param name="IsAccepted">False when the reading never counts.</param>
/// <param name="Reason">Why.</param>
/// <param name="DecidedBy">Who decided.</param>
/// <param name="DecidedAt">When.</param>
public sealed record MeasurementReviewItem(bool IsAccepted, string Reason, string? DecidedBy, DateTimeOffset DecidedAt);

/// <param name="Id">The reading.</param>
/// <param name="Value">In the unit of the measurement.</param>
/// <param name="ObservedAt">When it was read.</param>
/// <param name="RecordedAt">When it was written down.</param>
/// <param name="RecordedBy">Who wrote it down.</param>
/// <param name="Origin">The system that sent it.</param>
/// <param name="ExternalId">The identifier of that system.</param>
/// <param name="Work">The work during which it was read, when the person sees it.</param>
/// <param name="Device">The measuring device at that time, when the person sees it.</param>
/// <param name="ReviewReason">Why it had to wait for a planner.</param>
/// <param name="Review">The decision. Null while it waits, and for a reading that never waited.</param>
public sealed record MeasurementReadingItem(
    Guid Id, decimal Value, DateTimeOffset ObservedAt, DateTimeOffset RecordedAt, string? RecordedBy, string? Origin,
    string? ExternalId, MeterWork? Work, AssetReference? Device, ReviewReason? ReviewReason, MeasurementReviewItem? Review);

/// <param name="ReadingId">The reading.</param>
/// <param name="ObservedAt">When it was read.</param>
/// <param name="Value">What it showed.</param>
/// <param name="IsOutside">Compared with the limits of its own time. Null when there were none.</param>
/// <param name="AlarmId">The alarm during which it was outside.</param>
public sealed record MeasurementPoint(
    Guid ReadingId, DateTimeOffset ObservedAt, decimal Value, bool? IsOutside, Guid? AlarmId);

/// <param name="Unit">The unit of every value.</param>
/// <param name="From">The beginning of the period.</param>
/// <param name="To">The end of the period.</param>
/// <param name="IsCut">There are more points. These are the latest ones.</param>
/// <param name="Points">The oldest first. A time without a reading has no point, never a zero.</param>
/// <param name="Limits">The versions that counted in the period, the oldest first.</param>
/// <param name="Alarms">The alarms of the period, the oldest first.</param>
public sealed record MeasurementSeries(
    string Unit, DateTimeOffset From, DateTimeOffset To, bool IsCut, IReadOnlyList<MeasurementPoint> Points,
    IReadOnlyList<MeasurementLimitItem> Limits, IReadOnlyList<MeasurementAlarmItem> Alarms);
