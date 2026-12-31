using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Security;

/// <summary>
/// What makes a program of rounds a patrol route. The order of the points, the frequency and the people are the ones of the
/// program itself (ADR-0066).
/// </summary>
public sealed class PatrolProgram : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ProgramId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>What the people call the time of the round, for example "Night". It is not a shift of a person.</summary>
    public required string Shift { get; set; }
}

/// <summary>What makes a round a patrol. It keeps what the route said when the round was made.</summary>
public sealed class PatrolRound : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid RoundId { get; init; }

    public required Guid FacilityId { get; init; }

    public required string Shift { get; init; }

    /// <summary>When the points that nobody has visited are raised. Empty once that has happened, or when the round ended.</summary>
    public DateTimeOffset? NoticeAt { get; set; }
}

/// <summary>Somebody read the label at a point. Nothing says where the device was, and nothing asks for it.</summary>
public sealed class PatrolVisit : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid CheckpointId { get; init; }

    public required Guid FacilityId { get; init; }

    public required Guid VisitedBy { get; init; }

    public required DateTimeOffset VisitedAt { get; init; }
}

public enum PatrolMissReason
{
    /// <summary>The time of the round was over, and nobody had been there.</summary>
    NotVisited,

    /// <summary>Somebody left the point out and said why.</summary>
    LeftOut,
}

/// <summary>A point that was raised as missed. The key is the point, so it is raised once whatever happens at the same time.</summary>
public sealed class PatrolMiss : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid CheckpointId { get; init; }

    public required Guid FacilityId { get; init; }

    public required PatrolMissReason Reason { get; init; }

    public required DateTimeOffset RaisedAt { get; init; }
}
