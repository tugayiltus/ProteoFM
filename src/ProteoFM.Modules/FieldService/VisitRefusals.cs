using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.FieldService;

internal static class VisitRefusals
{
    public const string AlreadyPlanned = "visit.already_planned";
    public const string HasArrived = "visit.has_arrived";
    public const string NotArrived = "visit.not_arrived";
    public const string HasFinished = "visit.has_finished";
    public const string IsCancelled = "visit.is_cancelled";
    public const string IsClosed = "visit.is_closed";
    public const string TooEarly = "visit.too_early";
    public const string WrongPosition = "visit.wrong_position";

    public static RejectedException Refuse(string code) => new(RejectionKind.Conflict, code);
}
