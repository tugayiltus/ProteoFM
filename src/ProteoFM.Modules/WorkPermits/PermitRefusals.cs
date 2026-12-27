using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkPermits;

internal static class PermitRefusals
{
    /// <summary>Two people started a permit of the same type for the same work at the same moment.</summary>
    public const string AlreadyActive = "work_permit.already_active";

    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    public static RejectedException Changed() => new(RejectionKind.Conflict, "version.conflict");

    /// <summary>The work may not begin or go on without a permit that is valid now.</summary>
    public static RejectedException Needed() => new(RejectionKind.Conflict, "work_permit.needed");

    /// <summary>For the person of a vendor. It says that the work may not begin, and nothing about a permit.</summary>
    public static RejectedException NotForVendor() => new(RejectionKind.Conflict, "vendor_job.needs_permit");

    /// <summary>Somebody has already taken the permit to a state that does not allow the step.</summary>
    public static RejectedException WrongState() => new(RejectionKind.Conflict, "work_permit.wrong_state");

    /// <summary>The person has a part in the work, or has handed the place back.</summary>
    public static RejectedException OwnDecision() => new(RejectionKind.Conflict, "work_permit.own_decision");

    /// <summary>The person has said that the work needs no permit, so somebody else has to do it.</summary>
    public static RejectedException LiftedByWorker() => new(RejectionKind.Conflict, "work_permit.lifted_by_worker");

    /// <summary>The work or the type has changed since the permit was written.</summary>
    public static RejectedException Outdated() => new(RejectionKind.Conflict, "work_permit.outdated");

    /// <summary>The period has not begun or is over.</summary>
    public static RejectedException OutsidePeriod() => new(RejectionKind.Conflict, "work_permit.outside_period");

    public static RejectedException CrewUnqualified() => new(RejectionKind.Conflict, "work_permit.crew_unqualified");

    /// <summary>The crew has not handed the place back.</summary>
    public static RejectedException NotHandedBack() => new(RejectionKind.Conflict, "work_permit.not_handed_back");

    public static RejectedException AnotherActive() => new(RejectionKind.Conflict, AlreadyActive);

    public static RejectedException TypeUnpublished() => new(RejectionKind.Conflict, "work_permit_type.not_published");

    public static RejectedException TypeIncomplete() => new(RejectionKind.Conflict, "work_permit_type.incomplete");

    /// <summary>Work still needs permits of the type, so it stays in use.</summary>
    public static RejectedException TypeRequired() => new(RejectionKind.Conflict, "work_permit_type.required");

    public static RejectedException SystemType() => new(RejectionKind.Conflict, "work_permit_type.system");
}
