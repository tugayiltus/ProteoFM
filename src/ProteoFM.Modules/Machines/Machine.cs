using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Machines;

/// <summary>What a machine says about its own event. It decides nothing: a planner does that for each code.</summary>
public enum MachineEventKind
{
    Fault,
    Warning,
    Downtime,
}

public enum MachineEventState
{
    Opened,
    Ended,
}

/// <summary>Why a person has to look at a message. The message is kept and changed nothing.</summary>
public enum MachineReview
{
    /// <summary>A later message of the same device and code was there already.</summary>
    OutOfOrder,

    /// <summary>Nothing was open that could end.</summary>
    EndWithoutStart,

    EndBeforeStart,

    /// <summary>The asset stood still at this time already, and that downtime is over.</summary>
    Overlap,

    /// <summary>The asset, its place or its site is out of use, or the asset is only a sample.</summary>
    AssetOutOfUse,

    /// <summary>The machine runs again, but a person entered or corrected the downtime. The person ends it.</summary>
    HeldByPerson,
}

/// <summary>
/// A code of an outside system with the meaning that a planner gave it. One that nobody knows yet is added by the first
/// message that carries it, so it can be found and named. Only a code that a planner marked opens a downtime.
/// </summary>
public sealed class MachineCode : ITenantOwned
{
    internal const string Subject = "machine_code";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string SourceSystem { get; init; }

    public required string Code { get; init; }

    /// <summary>Null as long as nobody named it.</summary>
    public string? Meaning { get; set; }

    /// <summary>True when an alarm with this code is a confirmed downtime.</summary>
    public bool IsDowntime { get; set; }

    /// <summary>The kind of the follow-up work. Only for a downtime, like the two values after it.</summary>
    public Guid? WorkTypeId { get; set; }

    public Guid? CategoryId { get; set; }

    public WorkPriority? Priority { get; set; }

    /// <summary>Who decided about it last. Downtimes and work of this code are made for this person.</summary>
    public Guid? ChangedBy { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>
/// The machine that a system calls by a key, and the asset that it is. It has nothing with which a machine could be told to
/// do something (ADR-0083).
/// </summary>
public sealed class MachineDevice : ITenantOwned
{
    internal const string Subject = "machine_device";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string SourceSystem { get; init; }

    public required string Key { get; init; }

    /// <summary>It never changes. When the key belongs to another machine later, that is a new device.</summary>
    public required Guid AssetId { get; init; }

    public bool IsActive { get; set; } = true;

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>One code of one device from its start to its end.</summary>
public sealed class MachineAlarm : ITenantOwned
{
    internal const string Subject = "machine_alarm";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid DeviceId { get; init; }

    public required Guid CodeId { get; init; }

    public required MachineEventKind Kind { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }

    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Null when the machine ended it.</summary>
    public Guid? EndedBy { get; set; }

    /// <summary>Why a person ended it.</summary>
    public string? EndReason { get; set; }

    /// <summary>The downtime that it belongs to. Several alarms of an asset share one.</summary>
    public Guid? DowntimeId { get; set; }

    /// <summary>True when it opened this downtime, and no person did.</summary>
    public bool OpenedDowntime { get; set; }

    /// <summary>The follow-up work. The end of the alarm never changes it.</summary>
    public Guid? WorkOrderId { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>A message of a machine, as it came. Only the note of the review is added later.</summary>
public sealed class MachineEvent : ITenantOwned
{
    internal const string Subject = "machine_event";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string SourceSystem { get; init; }

    /// <summary>What the system calls the message. The same message counts once.</summary>
    public required string MessageId { get; init; }

    public required Guid DeviceId { get; init; }

    public required Guid CodeId { get; init; }

    public required MachineEventKind Kind { get; init; }

    public required MachineEventState State { get; init; }

    /// <summary>The time of the machine.</summary>
    public required DateTimeOffset OccurredAt { get; init; }

    public required DateTimeOffset ReceivedAt { get; init; }

    public required Guid ConnectorId { get; init; }

    public Guid? AlarmId { get; set; }

    public MachineReview? Review { get; set; }

    public Guid? ReviewedBy { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public string? ReviewNote { get; set; }

    public int Version { get; set; } = 1;
}
