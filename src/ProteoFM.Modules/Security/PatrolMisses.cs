using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Notifications;

namespace ProteoFM.Modules.Security;

/// <summary>Raises the points of a patrol that nobody visited. Whoever calls it holds the row of the patrol and saves.</summary>
public sealed class PatrolMisses(ProteoDbContext context, Notifier notifier)
{
    /// <summary>
    /// Raises what was not raised before. The sweep calls it when the time of the round is over, and the last point calls it
    /// when the round ends earlier. The planners get one message for the round, not one for each point.
    /// </summary>
    internal async Task RaiseAsync(
        PatrolRound patrol, IReadOnlyList<InspectionRoundCheckpoint> checkpoints, Guid? userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        patrol.NoticeAt = null;
        var ids = checkpoints.Select(row => row.Id).ToList();
        var settled = await context.PatrolVisits.Where(row => ids.Contains(row.CheckpointId)).Select(row => row.CheckpointId)
            .Union(context.PatrolMisses.Where(row => ids.Contains(row.CheckpointId)).Select(row => row.CheckpointId))
            .ToListAsync(cancellationToken);
        var missed = checkpoints.Where(row => !settled.Contains(row.Id)).Select(row => new PatrolMiss
        {
            TenantId = patrol.TenantId,
            CheckpointId = row.Id,
            FacilityId = patrol.FacilityId,
            Reason = row.Outcome == CheckpointOutcome.LeftOut ? PatrolMissReason.LeftOut : PatrolMissReason.NotVisited,
            RaisedAt = now,
        }).ToList();
        if (missed.Count == 0)
        {
            return;
        }

        context.AddRange(missed);
        var planners = await notifier.PlannersOfAsync(patrol.FacilityId, default, cancellationToken);
        notifier.NotifyAboutPatrol(
            patrol.RoundId, $"patrol_missed:{patrol.RoundId}", userId,
            planners.Select(user => new NotificationTarget(user, NotificationKind.PatrolPointMissed)));
    }

    /// <summary>Follows the end of a round. Does nothing for a round that is no patrol.</summary>
    internal async Task FollowAsync(
        InspectionRound round, IReadOnlyList<InspectionRoundCheckpoint> checkpoints, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (await context.PatrolRounds.SingleOrDefaultAsync(row => row.RoundId == round.Id, cancellationToken) is { } patrol)
        {
            await RaiseAsync(patrol, checkpoints, userId, now, cancellationToken);
        }
    }
}
