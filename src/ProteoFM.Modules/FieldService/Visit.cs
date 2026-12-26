using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldService;

public enum VisitState
{
    Planned,
    Arrived,
    Finished,

    /// <summary>The time was taken back before anybody arrived.</summary>
    Cancelled,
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

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;

    internal static VisitState StateOf(DateTimeOffset? arrivedAt, DateTimeOffset? finishedAt, bool isReleased) =>
        (arrivedAt, finishedAt) switch
        {
            (_, not null) => VisitState.Finished,
            (not null, _) => VisitState.Arrived,
            _ => isReleased ? VisitState.Cancelled : VisitState.Planned,
        };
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
