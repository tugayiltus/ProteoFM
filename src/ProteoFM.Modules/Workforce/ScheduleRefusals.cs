using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Workforce;

/// <summary>Why a person cannot get work at a time. The assistant gives the same reasons.</summary>
internal static class ScheduleRefusals
{
    public const string NoPermission = "schedule.no_permission";
    public const string NoZone = "schedule.no_zone";
    public const string NoWorkType = "schedule.no_work_type";
    public const string NoSkill = "schedule.no_skill";

    /// <summary>A qualification that the work needs is missing, or does not hold for the whole time.</summary>
    public const string NotQualified = "schedule.not_qualified";

    public const string NoTime = "schedule.no_time";
    public const string EstimateMissing = "schedule.estimate_missing";

    /// <summary>A planner took the work from a person. The assistant leaves it alone.</summary>
    public const string LeftByHand = "schedule.left_by_hand";

    public const string OutsideShift = "schedule.outside_shift";
    public const string Absent = "schedule.absent";
    public const string Overlap = "schedule.overlap";
    public const string AlreadyBooked = "schedule.already_booked";
    public const string SameShift = "schedule.same_shift";
    public const string WrongTeam = "schedule.wrong_team";
    public const string AssignmentOff = "schedule.assignment_off";
    public const string PolicyChanged = "schedule.policy_changed";
    public const string LeaveOverlap = "schedule.leave_overlap";

    /// <summary>Somebody has decided about the leave, or it is over.</summary>
    public const string LeaveClosed = "schedule.leave_closed";

    /// <summary>Somebody else can decide about the leave of this planner.</summary>
    public const string OwnLeave = "schedule.own_leave";

    public static RejectedException Refuse(string code) => new(RejectionKind.Conflict, code);
}
