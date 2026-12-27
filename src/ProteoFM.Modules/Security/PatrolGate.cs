using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>Decides whether the questions of a point may be answered. The rounds ask it for every way in.</summary>
public sealed class PatrolGate(ProteoDbContext context, EventRecorder events)
{
    /// <param name="typed">What the camera read or the person typed. Null for no code.</param>
    internal async Task AdmitAsync(
        InspectionRound round, InspectionRoundCheckpoint checkpoint, string? typed, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!await context.PatrolRounds.AnyAsync(row => row.RoundId == round.Id, cancellationToken))
        {
            return;
        }

        var isVisited = await context.PatrolVisits.AnyAsync(row => row.CheckpointId == checkpoint.Id, cancellationToken);
        if (typed is null)
        {
            if (!isVisited)
            {
                throw PatrolRefusals.NotConfirmed();
            }

            return;
        }

        var labelId = await context.FindPlaceLabelAsync(
            checkpoint.FacilityId, checkpoint.LocationId, typed, cancellationToken) ?? throw PatrolRefusals.WrongPlace();
        if (!isVisited)
        {
            context.Add(new PatrolVisit
            {
                TenantId = round.TenantId,
                CheckpointId = checkpoint.Id,
                FacilityId = round.FacilityId,
                VisitedBy = userId,
                VisitedAt = now,
            });
            events.Audit(
                "patrol.point_visited", InspectionRound.Subject, round.Id, userId, new { checkpointId = checkpoint.Id, labelId });
        }
    }

    /// <summary>A point of a patrol is visited, or left out with a reason.</summary>
    internal async Task RequireLeftOutAsync(
        InspectionRound round, CheckpointOutcome outcome, CancellationToken cancellationToken)
    {
        if (outcome != CheckpointOutcome.LeftOut
            && await context.PatrolRounds.AnyAsync(row => row.RoundId == round.Id, cancellationToken))
        {
            throw PatrolRefusals.OnlyLeftOut();
        }
    }
}
