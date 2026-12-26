using System.Linq.Expressions;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldService;

public enum VisitState
{
    Planned,
    Arrived,
    Finished,

    /// <summary>The time was taken back before anybody arrived.</summary>
    Cancelled,

    /// <summary>Somebody else ended it after the arrival. Nobody knows when the person left.</summary>
    Closed,
}

/// <summary>Why a visit ended without the person who was there.</summary>
public enum VisitClosing
{
    /// <summary>A planner of the site ended it and wrote a reason.</summary>
    ByPlanner,

    /// <summary>The work is sensitive now, the person left the teams that handle it, or was cleared.</summary>
    AccessLost,
}

/// <summary>The two actions of a visit that may carry a position.</summary>
public enum VisitStep
{
    Arrive,
    Finish,
}

/// <summary>One visit for a piece of work. The booking holds the person and the planned time (ADR-0056).</summary>
public sealed class Visit : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid BookingId { get; set; }

    public DateTimeOffset? ArrivedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>What the technician wrote at the end.</summary>
    public string? Note { get; set; }

    /// <summary>When somebody else ended the visit. It is not the time when the person left.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    public Guid? ClosedBy { get; private set; }

    public VisitClosing? Closing { get; private set; }

    /// <summary>The words of the planner. Empty when access was lost.</summary>
    public string? CloseReason { get; private set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    /// <summary>Somebody is there: the visit has begun and nobody has ended it.</summary>
    internal static Expression<Func<Visit, bool>> IsRunning { get; } =
        row => row.ArrivedAt != null && row.FinishedAt == null && row.ClosedAt == null;

    internal VisitState StateOf(bool isReleased) => (ArrivedAt, FinishedAt, ClosedAt) switch
    {
        (_, _, not null) => VisitState.Closed,
        (_, not null, _) => VisitState.Finished,
        (not null, _, _) => VisitState.Arrived,
        _ => isReleased ? VisitState.Cancelled : VisitState.Planned,
    };

    internal void Close(VisitClosing closing, Guid actorUserId, string? reason, DateTimeOffset now)
    {
        Closing = closing;
        ClosedBy = actorUserId;
        CloseReason = reason;
        ClosedAt = now;
    }
}

/// <summary>Where the device was at one action. There is a row only when the person allowed it for this action.</summary>
public sealed class VisitPosition : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid VisitId { get; init; }

    public required VisitStep Step { get; init; }

    public required double Latitude { get; init; }

    public required double Longitude { get; init; }

    public double? AccuracyMeters { get; init; }

    /// <summary>When the device measured it. The age of the position is counted from here.</summary>
    public required DateTimeOffset MeasuredAt { get; init; }
}
