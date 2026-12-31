using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Integrations;

public enum LedgerState
{
    /// <summary>The worker sends it next. A correction waits here until the ledger has the line that it corrects.</summary>
    Waiting,

    /// <summary>The ledger has it and gave it a number.</summary>
    Accepted,

    /// <summary>The ledger answered that it does not take the line. A person repeats it when the reason is gone.</summary>
    Refused,

    /// <summary>No answer came, so nobody knows whether the ledger has it. The worker tries again a few times.</summary>
    Failed,
}

/// <summary>Why a line is not in the ledger. Texts of the outside system are not kept.</summary>
public enum LedgerProblem
{
    /// <summary>The period of the day is closed there.</summary>
    PeriodClosed,

    /// <summary>The line names no cost centre, or one that the ledger does not know.</summary>
    CostCentreUnknown,

    /// <summary>Any other reason of the ledger.</summary>
    Rejected,

    NoAnswer,

    /// <summary>The connection was closed, its time is over, or it may not do this at the site any more.</summary>
    ConnectionEnded,
}

/// <summary>What a line of the ledger is about.</summary>
public enum LedgerLineKind
{
    Issue,

    /// <summary>Material that came back from the work. Quantity and amount are below zero.</summary>
    Return,
    Labour,
    OutsideService,

    /// <summary>Takes back a line that is in the ledger, and names it. It is no expense.</summary>
    Correction,
}

/// <summary>The unit of a quantity: that of the part, or one of the last two.</summary>
public enum LedgerUnit
{
    Piece,
    Pair,
    Set,
    Box,
    Roll,
    Meter,
    SquareMeter,
    Liter,
    Kilogram,
    Minute,

    /// <summary>An outside service without counted hours.</summary>
    Service,
}

/// <summary>
/// One line of cost on its way into the ledger of an outside system. A line of cost has at most one, whatever connection sends
/// it, and its id is the key in the ledger. So a repeated line is recognised there. Amount, currency and day stand in the line of
/// cost, which never changes (ADR-0081).
/// </summary>
public sealed class LedgerLine : ITenantOwned
{
    internal const string Subject = "ledger_line";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid CostEntryId { get; init; }

    /// <summary>A later connection of the same system can go on with the line.</summary>
    public required Guid ConnectorId { get; set; }

    /// <summary>The line that this one takes back.</summary>
    public Guid? CorrectsId { get; init; }

    public required decimal Quantity { get; init; }

    public required LedgerUnit Unit { get; init; }

    /// <summary>The code of the department that pays. It stays as it is while nobody knows what the ledger has.</summary>
    public string? CostCentre { get; set; }

    public LedgerState State { get; set; }

    public LedgerProblem? Problem { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset? NextTryAt { get; set; }

    /// <summary>The number that the ledger gave the line.</summary>
    public string? AcceptanceNumber { get; set; }

    /// <summary>The person who sent it last.</summary>
    public required Guid SentBy { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? AnsweredAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>Tells the worker that a line waits.</summary>
internal sealed record LedgerEvent([property: JsonRequired] Guid LineId);
