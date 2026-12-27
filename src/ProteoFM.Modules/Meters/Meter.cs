using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

public enum MeterKind
{
    /// <summary>It only rises, for example hours, kilometres or strokes.</summary>
    Counter,

    /// <summary>It shows a value of the moment, for example a temperature.</summary>
    Gauge,
}

/// <summary>
/// What is measured on one asset. Its site is the present site of the asset. A gauge with a definition is a measurement
/// that has to stay inside limits, and it can also stand at a location (ADR-0057).
/// </summary>
public sealed class Meter : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Empty exactly for a measurement at a location.</summary>
    public Guid? AssetId { get; init; }

    /// <summary>Only for a measurement: the building, floor or area.</summary>
    public Guid? LocationId { get; init; }

    public required string Name { get; set; }

    /// <summary>Never changes, because the history is written in it.</summary>
    public required string Unit { get; init; }

    /// <summary>Never changes.</summary>
    public required MeterKind Kind { get; init; }

    public required int IntervalDays { get; set; }

    /// <summary>The title of the work that asks for a reading.</summary>
    public required string ReadingTitle { get; set; }

    public required Guid ReadingWorkTypeId { get; set; }

    public required Guid ReadingTeamId { get; set; }

    public required DateTimeOffset NextReadingAt { get; set; }

    /// <summary>When the worker looks whether it has to ask for a reading. Empty for a meter out of use.</summary>
    public DateTimeOffset? AskAt { get; set; }

    /// <summary>How often the counter was reset.</summary>
    public int Epoch { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Counts the changes of people, also the readings.</summary>
    public int Version { get; set; } = 1;

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The work that asks for a reading names this person.</summary>
    public required Guid ChangedBy { get; set; }
}

public enum MeterReadingKind
{
    Reading,

    /// <summary>The counter starts again from this value.</summary>
    Reset,
}

/// <summary>Why a reading waits until a planner has looked at it.</summary>
public enum ReviewReason
{
    /// <summary>The measuring device was not in use, or it did not work.</summary>
    DeviceOutOfUse,

    /// <summary>The calibration of the measuring device had ended.</summary>
    CalibrationEnded,
}

/// <summary>One line of the history. It is only added. A correction is a new line that takes the place of another one.</summary>
public sealed class MeterReading : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    public required MeterReadingKind Kind { get; init; }

    /// <summary>The number of resets before it.</summary>
    public required int Epoch { get; init; }

    public required decimal Value { get; init; }

    /// <summary>When somebody read the meter. It can be long before the record.</summary>
    public required DateTimeOffset ObservedAt { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }

    public required Guid RecordedBy { get; init; }

    /// <summary>The work during which the meter was read.</summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>The line that no longer counts.</summary>
    public Guid? CorrectsId { get; init; }

    /// <summary>Set exactly for a correction and a reset.</summary>
    public string? Reason { get; init; }

    /// <summary>The system that sent it. Empty for a reading that a person typed in.</summary>
    public string? Origin { get; init; }

    /// <summary>The identifier that the system gave. Both together exist once in the organization, for every kind of meter.</summary>
    public string? ExternalId { get; init; }

    /// <summary>The device of the measurement at that time.</summary>
    public Guid? DeviceId { get; init; }

    /// <summary>Set when it does not count before a planner accepts it.</summary>
    public ReviewReason? ReviewReason { get; init; }
}

public enum MeterCondition
{
    Above,
    Below,
    Equal,

    /// <summary>Every so many units of use since the last maintenance.</summary>
    EveryUse,
}

/// <summary>Which value makes work, and what the work says.</summary>
public sealed class MeterRule : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    /// <summary>Never changes, because the crossings mean something else for each condition.</summary>
    public required MeterCondition Condition { get; init; }

    /// <summary>The limit, or the units of use between two maintenances.</summary>
    public required decimal Threshold { get; set; }

    /// <summary>The counter at the last maintenance, as a planner knows it. Set exactly for a rule by use.</summary>
    public decimal? StartValue { get; set; }

    /// <summary>The number of resets when the planner named the start.</summary>
    public required int StartEpoch { get; set; }

    public required DateTimeOffset StartSetAt { get; set; }

    public required string Title { get; set; }

    public required string Description { get; set; }

    public required Guid WorkTypeId { get; set; }

    public Guid? CategoryId { get; set; }

    public required WorkPriority Priority { get; set; }

    public required Guid TeamId { get; set; }

    public bool IsActive { get; set; } = true;

    public int Version { get; set; } = 1;

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The work of the rule names this person.</summary>
    public required Guid ChangedBy { get; set; }
}

/// <summary>One time that a rule was met. It makes one work order.</summary>
public sealed class MeterCrossing : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid RuleId { get; init; }

    /// <summary>1, 2, 3 and so on for one rule. Each number exists once.</summary>
    public required int Period { get; init; }

    public required Guid ReadingId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required DateTimeOffset CrossedAt { get; init; }

    /// <summary>When the value was good again. Always empty for a rule by use, whose period ends with its work.</summary>
    public DateTimeOffset? EndedAt { get; set; }
}

/// <summary>A work order that asks for a reading. A meter has at most one without an answer.</summary>
public sealed class MeterReadingTask : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MeterId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required DateTimeOffset AskedAt { get; init; }

    /// <summary>When a present reading came, or when the work turned out to have ended without one.</summary>
    public DateTimeOffset? AnsweredAt { get; set; }
}
