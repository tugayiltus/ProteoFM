using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Security;

namespace ProteoFM.Modules.Inspections;

/// <summary>Ends a round with its last checkpoint. Whoever calls it holds the round and saves.</summary>
public sealed class InspectionRoundClosing(
    ProteoDbContext context, InspectionForms forms, CleaningClosing cleaning, PatrolMisses patrols,
    EventRecorder events)
{
    internal async Task CloseWhenSettledAsync(
        InspectionRound round, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var checkpoints = await context.InspectionRoundCheckpoints.Where(row => row.RoundId == round.Id)
            .ToListAsync(cancellationToken);
        var ids = checkpoints.ConvertAll(row => (Guid?)row.Id);

        // The last change is not stored yet, so the states are compared here and not in the database.
        var inspections = (await context.Inspections.Where(row => ids.Contains(row.RoundCheckpointId))
            .ToListAsync(cancellationToken))
            .Where(row => row.Status == InspectionStatus.HandedIn).ToDictionary(row => row.RoundCheckpointId!.Value);
        if (checkpoints.Exists(row => row.Outcome is null && !inspections.ContainsKey(row.Id)))
        {
            return;
        }

        var scores = new List<decimal>();
        foreach (var checkpoint in checkpoints)
        {
            if (await ScoreOfAsync(checkpoint, inspections.GetValueOrDefault(checkpoint.Id), cancellationToken) is { } score)
            {
                scores.Add(score);
            }
        }

        round.FinishedAt = now;
        round.Score = InspectionResult.MeanOf(scores);
        round.IsNonconforming = inspections.Values.Any(row => row.IsNonconforming == true);
        events.Audit("inspection_round.finished", InspectionRound.Subject, round.Id, userId);
        await cleaning.FollowAsync(round, checkpoints, userId, now, cancellationToken);
        await patrols.FollowAsync(round, checkpoints, userId, now, cancellationToken);
    }

    /// <returns>Null when the checkpoint is not in the divisor.</returns>
    private async Task<decimal?> ScoreOfAsync(
        InspectionRoundCheckpoint checkpoint, Inspection? inspection, CancellationToken cancellationToken) =>
        checkpoint.Outcome switch
        {
            null => inspection!.Score,
            CheckpointOutcome.NotApplicable => null,
            CheckpointOutcome.LeftOut =>
                await forms.HasScoreAsync(checkpoint.ProcedureVersionId, cancellationToken) ? 0 : null,
            _ => throw new InvalidOperationException($"The outcome {checkpoint.Outcome} is unknown."),
        };
}
