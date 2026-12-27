using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Notifications;

namespace ProteoFM.Modules.Cleaning;

/// <summary>What follows when a round of cleaning ends. Whoever calls it holds the round and saves.</summary>
public sealed class CleaningClosing(ProteoDbContext context, InspectionRoundMaker maker, Notifier notifier)
{
    /// <summary>
    /// Places that were left out get one round that makes up for them, and the planners hear of it. A place that is left out
    /// there too stays with the planners, so that rounds do not follow each other without an end.
    /// </summary>
    internal async Task FollowAsync(
        InspectionRound round, IReadOnlyList<InspectionRoundCheckpoint> checkpoints, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var cleaning = await context.CleaningRounds.SingleOrDefaultAsync(row => row.RoundId == round.Id, cancellationToken);
        if (cleaning is null)
        {
            return;
        }

        cleaning.NoticeAt = null;
        var leftOut = checkpoints.Where(row => row.Outcome == CheckpointOutcome.LeftOut).OrderBy(row => row.Position).ToList();
        if (leftOut.Count == 0)
        {
            return;
        }

        if (cleaning.Repeats is not (CleaningRepeat.MakeUp or CleaningRepeat.NotStarted))
        {
            var program = await context.InspectionPrograms.SingleAsync(row => row.Id == round.ProgramId, cancellationToken);
            maker.Repeat(program, cleaning, leftOut, CleaningRepeat.MakeUp, userId, now);
        }

        var planners = await notifier.PlannersOfAsync(round.FacilityId, default, cancellationToken);
        notifier.NotifyAboutRound(
            round.Id, $"cleaning_left_out:{round.Id}", userId,
            planners.Select(user => new NotificationTarget(user, NotificationKind.CleaningPlaceLeftOut)));
    }
}
