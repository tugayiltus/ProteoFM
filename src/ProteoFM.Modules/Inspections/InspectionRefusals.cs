using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

internal static class InspectionRefusals
{
    public static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    public static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>It is handed in or cancelled, or nobody has begun, or its work is not in progress.</summary>
    public static RejectedException WrongStatus() => new(RejectionKind.Conflict, "inspection.wrong_status");

    public static RejectedException AlreadyOpen() => new(RejectionKind.Conflict, "inspection.already_open");

    /// <summary>A round of work is inspected once. The next round begins when the work is returned or opened again.</summary>
    public static RejectedException AlreadyHandedIn() => new(RejectionKind.Conflict, "inspection.already_handed_in");

    public static RejectedException NoProcedure() => new(RejectionKind.Mismatch, "inspection.no_procedure");

    public static RejectedException HiddenField() => new(RejectionKind.Mismatch, "inspection.hidden_field");

    /// <param name="fault">The value of a field says it by the name of the fault.</param>
    public static RejectedException WrongAnswer(AnswerFault fault) => new(RejectionKind.Invalid, "inspection.wrong_answer")
    {
        Errors = new Dictionary<string, string[]> { ["answer"] = [fault.ToString()] },
    };

    /// <param name="faults">What is missing or wrong, by the field. The values are names of <see cref="AnswerFault"/>.</param>
    public static RejectedException Incomplete(ILookup<Guid, AnswerFault> faults) =>
        new(RejectionKind.Mismatch, "inspection.incomplete")
        {
            Errors = faults.ToDictionary(field => field.Key.ToString(), field => field.Select(fault => fault.ToString()).ToArray()),
        };

    /// <summary>The same answer for a number that nobody knows and for one that something else has.</summary>
    public static RejectedException WrongSerial() => new(RejectionKind.Mismatch, "inspection.wrong_serial");

    /// <summary>The scan has not let the evidence of these fields through, or not yet.</summary>
    /// <param name="fieldIds">The fields with that evidence.</param>
    /// <param name="fault">What each of them has.</param>
    public static RejectedException EvidenceNotClean(IEnumerable<Guid> fieldIds, AnswerFault fault) =>
        new(RejectionKind.Conflict, "inspection.evidence_not_clean")
        {
            Errors = fieldIds.ToDictionary(fieldId => fieldId.ToString(), _ => new[] { fault.ToString() }),
        };

    /// <summary>A marked copy still points to it.</summary>
    public static RejectedException OriginalInUse() => new(RejectionKind.Conflict, "inspection.original_in_use");

    public static RejectedException TooManyFiles() => new(RejectionKind.Conflict, "inspection.too_many_files");

    /// <summary>Nobody began the round in its window. A new one can be started by hand.</summary>
    public static RejectedException RoundMissed() => new(RejectionKind.Conflict, "inspection_round.missed");

    /// <summary>An earlier checkpoint is not settled, or this one is.</summary>
    public static RejectedException NotNext() => new(RejectionKind.Conflict, "inspection_round.not_next");

    public static RejectedException Outdated() => new(RejectionKind.Conflict, "version.conflict");
}
