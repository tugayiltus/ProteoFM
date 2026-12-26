using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>What a control looks at.</summary>
public enum ControlType
{
    /// <summary>An inspection that a law or an authority asks for.</summary>
    LegalInspection,
    SafetyTest,
    FunctionTest,
    Calibration,
    Other,
}

public enum ControlOutcome
{
    Passed,
    Failed,
}

/// <summary>
/// A control of an asset that comes back in a period of its own. It knows nothing of the maintenance plans, so no work and
/// no plan can end or move it. It goes with its asset and has no site of its own.
/// </summary>
public sealed class ControlPlan : ITenantOwned
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "control_plan";

    /// <summary>The hour of the day, in UTC, at which a reminder goes out.</summary>
    private const int NoticeHour = 6;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid AssetId { get; init; }

    public required string Title { get; set; }

    public required ControlType Type { get; set; }

    /// <summary>The membership of the person who makes the control. Exactly one of this and the outside body is set.</summary>
    public Guid? InspectorId { get; set; }

    /// <summary>The name of the company or authority that makes the control.</summary>
    public string? OutsideBody { get; set; }

    /// <summary>The standard or rule that asks for the control.</summary>
    public string? Standard { get; set; }

    public required RecurrenceUnit Unit { get; set; }

    public required int Every { get; set; }

    /// <summary>Only a control that passed, or a person, moves it.</summary>
    public required DateOnly NextDueOn { get; set; }

    /// <summary>How many days before the due day the inspector and the planners hear of it.</summary>
    public required int ReminderDays { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>When the worker reminds. Empty after the reminder and while the plan is out of use.</summary>
    public DateTimeOffset? NextNoticeAt { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    /// <summary>Starts the reminder for the present due day.</summary>
    internal void ScheduleNotice() => NextNoticeAt = IsActive
        ? new DateTimeOffset(NextDueOn.AddDays(-ReminderDays).ToDateTime(new TimeOnly(NoticeHour, 0)), TimeSpan.Zero)
        : null;

    /// <summary>
    /// Counts from the day of a control that passed. A record that is entered late never takes the due day back.
    /// </summary>
    /// <returns>True when the due day moved.</returns>
    internal bool MoveOnFrom(DateOnly performedOn)
    {
        var next = Unit.After(performedOn, Every, 1);
        if (next <= NextDueOn)
        {
            return false;
        }

        NextDueOn = next;
        return true;
    }
}

/// <summary>What one control found. Nobody can change it.</summary>
public sealed class ControlRecord : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid PlanId { get; init; }

    /// <summary>The due day that the control was for.</summary>
    public required DateOnly DueOn { get; init; }

    public required DateOnly PerformedOn { get; init; }

    public required ControlOutcome Outcome { get; init; }

    /// <summary>Who made it, as the plan said at that time.</summary>
    public Guid? InspectorId { get; init; }

    /// <summary>The outside body of the plan at that time.</summary>
    public string? OutsideBody { get; init; }

    public string? Note { get; init; }

    public required Guid RecordedBy { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }
}
