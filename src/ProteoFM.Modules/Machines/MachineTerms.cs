using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Machines;

/// <summary>A batch of messages, in the order in which they happened.</summary>
/// <param name="Events">From 1 to 100 messages.</param>
public sealed record NewMachineEvents([property: JsonRequired] IReadOnlyList<NewMachineEvent> Events)
{
    internal const int Most = 100;

    internal void Check()
    {
        if (Events is not { Count: > 0 and <= Most } || Events.Any(row => row is null))
        {
            throw FieldChecks.NotSupported("events");
        }
    }
}

/// <param name="MessageId">What the system calls the message. The same message can come again and counts once.</param>
/// <param name="Device">What the system calls the machine. Spaces around it do not count.</param>
/// <param name="Code">The code of the event in this system. Spaces around it do not count.</param>
/// <param name="Kind">What the machine says that it is.</param>
/// <param name="State">Whether it began or ended.</param>
/// <param name="OccurredAt">The time of the machine. It is kept to a microsecond.</param>
public sealed record NewMachineEvent(
    [property: JsonRequired] string MessageId, [property: JsonRequired] string Device, [property: JsonRequired] string Code,
    [property: JsonRequired] MachineEventKind Kind, [property: JsonRequired] MachineEventState State,
    [property: JsonRequired] DateTimeOffset OccurredAt)
{
    internal bool IsReadable =>
        IsText(MessageId, Lengths.Key) && IsText(Device?.Trim(), Lengths.Key) && IsText(Code?.Trim(), Lengths.Code);

    /// <summary>Of a readable message: the key and the code as they are kept when a person types them.</summary>
    internal NewMachineEvent Trimmed() => this with { Device = Device.Trim(), Code = Code.Trim() };

    private static bool IsText(string? text, int longest) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= longest && FieldChecks.CanBeStored(text);
}

/// <summary>What became of a message.</summary>
public enum MachineEventOutcome
{
    /// <summary>It is new and was kept.</summary>
    Stored,

    /// <summary>It is there already. It counts once.</summary>
    Repeated,

    /// <summary>Another message has this id already. The first one stays.</summary>
    Conflict,

    /// <summary>It was not taken. The reason says why.</summary>
    Refused,
}

public enum MachineEventRefusal
{
    /// <summary>A text is empty or too long.</summary>
    WrongField,

    /// <summary>The system has no device in use with this key at a site of the connection.</summary>
    UnknownDevice,

    Future,

    TooOld,
}

/// <param name="Index">The place in the batch, from 0.</param>
/// <param name="MessageId">What the system calls the message.</param>
/// <param name="Outcome">What became of it.</param>
/// <param name="Reason">Why it was refused.</param>
/// <param name="Review">Why a person will look at it.</param>
public sealed record MachineEventResult(
    int Index, string? MessageId, MachineEventOutcome Outcome, MachineEventRefusal? Reason, MachineReview? Review);

/// <param name="Stored">How many are new.</param>
/// <param name="Repeated">How many were there already.</param>
/// <param name="Conflicts">How many use the id of another message.</param>
/// <param name="Refused">How many were not taken.</param>
/// <param name="Items">Every message, in the order of the batch.</param>
public sealed record MachineEventAnswer(
    int Stored, int Repeated, int Conflicts, int Refused, IReadOnlyList<MachineEventResult> Items);

/// <param name="Meaning">What the code means. It is also the title of the follow-up work.</param>
/// <param name="IsDowntime">True confirms that the machine stands still when it sends this code.</param>
/// <param name="WorkTypeId">The kind of the follow-up work. Only for a downtime.</param>
/// <param name="CategoryId">The category of the follow-up work. Never a sensitive one.</param>
/// <param name="Priority">The priority of the follow-up work. Only for a downtime.</param>
public sealed record MachineCodeTerms(
    [property: JsonRequired] string Meaning, [property: JsonRequired] bool IsDowntime, Guid? WorkTypeId = null,
    Guid? CategoryId = null, WorkPriority? Priority = null)
{
    internal void Check(Dictionary<string, string[]> errors)
    {
        errors.CheckText("meaning", Meaning, Lengths.Name);
        if (IsDowntime)
        {
            Require(errors, "workTypeId", WorkTypeId is not null, "required");
            Require(errors, "priority", Priority is not null, "required");
        }
        else
        {
            Require(errors, "workTypeId", WorkTypeId is null, "not_supported");
            Require(errors, "categoryId", CategoryId is null, "not_supported");
            Require(errors, "priority", Priority is null, "not_supported");
        }
    }

    private static void Require(Dictionary<string, string[]> errors, string field, bool holds, string code)
    {
        if (!holds)
        {
            errors[field] = [code];
        }
    }
}

/// <summary>Names a code before the first message with it comes.</summary>
/// <param name="SourceSystem">The system of the connection that sends it.</param>
/// <param name="Code">The code in this system.</param>
/// <param name="Terms">What it means.</param>
public sealed record NewMachineCode(
    [property: JsonRequired] string SourceSystem, [property: JsonRequired] string Code,
    [property: JsonRequired] MachineCodeTerms Terms)
{
    internal void Check()
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("sourceSystem", SourceSystem, Lengths.Code);
        errors.CheckText("code", Code, Lengths.Code);
        Terms.Check(errors);
        RejectedException.ThrowIfAny(errors);
    }
}

/// <param name="Version">The version that the person saw.</param>
/// <param name="Terms">What the code means from now on. Alarms that are there stay as they are.</param>
public sealed record MachineCodeChange(
    [property: JsonRequired] int Version, [property: JsonRequired] MachineCodeTerms Terms)
{
    internal void Check()
    {
        var errors = new Dictionary<string, string[]>();
        Terms.Check(errors);
        RejectedException.ThrowIfAny(errors);
    }
}

/// <param name="SourceSystem">The system of the connection that sends its messages.</param>
/// <param name="Key">What this system calls the machine.</param>
/// <param name="AssetId">The asset that the machine is.</param>
public sealed record NewMachineDevice(
    [property: JsonRequired] string SourceSystem, [property: JsonRequired] string Key, [property: JsonRequired] Guid AssetId)
{
    internal void Check()
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("sourceSystem", SourceSystem, Lengths.Code);
        errors.CheckText("key", Key, Lengths.Key);
        RejectedException.ThrowIfAny(errors);
    }
}

/// <param name="Version">The version that the person saw.</param>
/// <param name="IsActive">False takes no more messages. Those that are there stay.</param>
public sealed record MachineDeviceChange([property: JsonRequired] int Version, [property: JsonRequired] bool IsActive);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Note">What the person found out.</param>
public sealed record MachineEventReview([property: JsonRequired] int Version, [property: JsonRequired] string Note);

/// <summary>Ends an alarm whose end never came. The downtime and the work stay as they are.</summary>
/// <param name="Version">The version that the person saw.</param>
/// <param name="Reason">Why the person knows that it is over.</param>
public sealed record MachineAlarmEnd([property: JsonRequired] int Version, [property: JsonRequired] string Reason);
