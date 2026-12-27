using ProteoFM.Modules.Inspections;

namespace ProteoFM.Modules.Security;

/// <param name="Round">What every round shows.</param>
/// <param name="Shift">What the route called the time when the round was made.</param>
/// <param name="Visited">At how many points somebody read the label.</param>
/// <param name="Missed">How many points were raised as missed. A late visit does not take that back.</param>
public sealed record PatrolItem(Guid Id, InspectionRoundItem Round, string Shift, int Visited, int Missed);

/// <param name="Stop">What every checkpoint shows.</param>
/// <param name="VisitedByName">Null when nobody was there yet, or when the person is not a member any more.</param>
/// <param name="MissedReason">Why the point was raised. Empty for one that was not.</param>
public sealed record PatrolPointItem(
    RoundCheckpointItem Stop, DateTimeOffset? VisitedAt, string? VisitedByName, PatrolMissReason? MissedReason,
    DateTimeOffset? RaisedAt);

/// <param name="NextCheckpointId">The first point that is not settled. Empty when the round is over.</param>
public sealed record PatrolDetails(
    Guid Id, PatrolItem Item, Guid? NextCheckpointId, IReadOnlyList<PatrolPointItem> Points, string? CreatedByName,
    DateTimeOffset CreatedAt);

/// <param name="Code">What the camera read or the person typed: the code of the label, or its address.</param>
public sealed record PatrolArrival(string Code);

/// <param name="Reason">Why nobody goes to the point this time.</param>
public sealed record PatrolOmission(string Reason);
