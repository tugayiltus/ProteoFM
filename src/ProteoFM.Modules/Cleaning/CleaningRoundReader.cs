using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Cleaning;

/// <summary>Shows the rounds of cleaning to everybody who sees the round underneath.</summary>
public sealed class CleaningRoundReader(
    ProteoDbContext context, OrganizationAccess access, InspectionRoundReader rounds, WorkOrderReader workOrders)
{
    /// <summary>The latest first.</summary>
    public Task<Page<CleaningRoundItem>> ListAsync(
        ActiveSession active, CleaningRoundFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return rounds.ListAsync(
            active, filter.Rounds,
            rows => rows.Where(row => context.CleaningRounds.Any(
                one => one.RoundId == row.Id && (filter.ZoneId == null || one.ZoneId == filter.ZoneId))),
            ToItemsAsync, page, cancellationToken);
    }

    public Task<CleaningRoundDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
            {
                var round = await rounds.FindAsync(grants, active.UserId, id, token);
                return await DescribeAsync(
                    grants, active.UserId, await rounds.DescribeAsync(round, grants, active.UserId, token), token);
            },
            cancellationToken);
    }

    internal async Task<CleaningRoundDetails> DescribeAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, InspectionRoundDetails round, CancellationToken cancellationToken)
    {
        if (!await context.CleaningRounds.AnyAsync(row => row.RoundId == round.Id, cancellationToken))
        {
            throw InspectionRefusals.NotFound();
        }

        var item = (await ToItemsAsync([round.Item], cancellationToken)).Single();
        var ids = round.Checkpoints.Select(stop => stop.Id).ToList();
        var confirmations = await context.CleaningConfirmations.Where(row => ids.Contains(row.CheckpointId))
            .ToDictionaryAsync(row => row.CheckpointId, cancellationToken);
        var check = await context.CleaningChecks.AsNoTracking()
            .SingleOrDefaultAsync(row => row.RoundId == round.Id, cancellationToken);
        var userIds = confirmations.Values.Select(row => row.ConfirmedBy).Append(check?.CheckedBy ?? Guid.Empty)
            .Distinct().ToList();
        var names = await context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        var works = await FollowUpsAsync(grants, userId, round.Id, cancellationToken);
        var repeats = await context.CleaningRounds.Where(row => row.RepeatsRoundId == round.Id)
            .Select(row => new { row.RoundId, row.Repeats }).ToListAsync(cancellationToken);
        return new CleaningRoundDetails(
            round.Id, item, round.NextCheckpointId,
            [
                .. round.Checkpoints.Select(stop =>
                {
                    var confirmation = confirmations.GetValueOrDefault(stop.Id);
                    return new CleaningCheckpointItem(
                        stop, confirmation?.ConfirmedAt,
                        confirmation is null ? null : names.GetValueOrDefault(confirmation.ConfirmedBy),
                        works.TryGetValue(stop.Id, out var workId) ? workId : null);
                }),
            ],
            round.CreatedByName, round.CreatedAt,
            check is null
                ? null
                : new CleaningCheckItem(check.Verdict, check.Reason, names.GetValueOrDefault(check.CheckedBy), check.CheckedAt),
            repeats.SingleOrDefault(row => row.Repeats is CleaningRepeat.MakeUp or CleaningRepeat.NotStarted)?.RoundId,
            repeats.SingleOrDefault(row => row.Repeats == CleaningRepeat.CleanAgain)?.RoundId,
            check is null && round.Item.FinishedAt is not null
                && AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, round.Item.FacilityId)
                && !await HasCleanedAsync(round.Id, userId, cancellationToken));
    }

    /// <summary>Whether the person confirmed a place of the round or handed in its work.</summary>
    internal async Task<bool> HasCleanedAsync(Guid roundId, Guid userId, CancellationToken cancellationToken) =>
        await context.InspectionRoundCheckpoints.AnyAsync(
            stop => stop.RoundId == roundId
                && (context.CleaningConfirmations.Any(row => row.CheckpointId == stop.Id && row.ConfirmedBy == userId)
                    || context.Inspections.Any(
                        row => row.RoundCheckpointId == stop.Id && row.Status == InspectionStatus.HandedIn
                            && row.HandedInBy == userId)),
            cancellationToken);

    /// <summary>The first follow-up of the place that had not ended when it was handed in with something wrong.</summary>
    /// <remarks>Only work that the reader may open. Whether work follows at all is decided without the reader.</remarks>
    private async Task<Dictionary<Guid, Guid>> FollowUpsAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid roundId, CancellationToken cancellationToken)
    {
        var rows = await (
            from stop in context.InspectionRoundCheckpoints
            where stop.RoundId == roundId
            join round in context.InspectionRounds on stop.RoundId equals round.Id
            join inspection in context.Inspections on stop.Id equals inspection.RoundCheckpointId
            where inspection.Status == InspectionStatus.HandedIn
                && context.Findings.Any(finding => finding.InspectionId == inspection.Id)
            from followUp in context.CleaningFollowUps
            where followUp.ProgramId == round.ProgramId && followUp.LocationId == stop.LocationId
                && (followUp.ClosedAt == null || followUp.ClosedAt > inspection.HandedInAt)
            orderby followUp.OpenedAt
            select new { stop.Id, followUp.WorkOrderId }).ToListAsync(cancellationToken);
        var first = rows.DistinctBy(row => row.Id).ToList();
        var workIds = first.ConvertAll(row => row.WorkOrderId);
        var openable = await workOrders.Visible(grants, userId).Where(work => workIds.Contains(work.Id))
            .Select(work => work.Id).ToListAsync(cancellationToken);
        return first.Where(row => openable.Contains(row.WorkOrderId)).ToDictionary(row => row.Id, row => row.WorkOrderId);
    }

    private async Task<List<CleaningRoundItem>> ToItemsAsync(
        List<InspectionRoundItem> items, CancellationToken cancellationToken)
    {
        var ids = items.ConvertAll(item => item.Id);
        var rows = await context.CleaningRounds.AsNoTracking().Where(row => ids.Contains(row.RoundId))
            .ToDictionaryAsync(row => row.RoundId, cancellationToken);
        var zoneIds = rows.Values.Select(row => row.ZoneId).Distinct().ToList();
        var zones = await context.Locations.Where(place => zoneIds.Contains(place.Id))
            .ToDictionaryAsync(place => place.Id, place => place.Name, cancellationToken);
        var stops = await context.InspectionRoundCheckpoints.Where(stop => ids.Contains(stop.RoundId))
            .GroupBy(stop => stop.RoundId).Select(group => new
            {
                group.Key,
                Confirmed = group.Count(stop => context.CleaningConfirmations.Any(row => row.CheckpointId == stop.Id)),
                Cleaned = group.Count(stop => context.Inspections.Any(
                    row => row.RoundCheckpointId == stop.Id && row.Status == InspectionStatus.HandedIn)),
            }).ToDictionaryAsync(group => group.Key, cancellationToken);
        var verdicts = await context.CleaningChecks.Where(row => ids.Contains(row.RoundId))
            .ToDictionaryAsync(row => row.RoundId, row => (CleaningVerdict?)row.Verdict, cancellationToken);
        return items.ConvertAll(item =>
        {
            var row = rows[item.Id];
            var (confirmed, cleaned) = (stops[item.Id].Confirmed, stops[item.Id].Cleaned);
            var isComplete = confirmed == item.Checkpoints && cleaned == item.Checkpoints;
            return new CleaningRoundItem(
                item.Id, item, StateOf(item.State, isComplete, verdicts.GetValueOrDefault(item.Id)), row.ZoneId,
                zones[row.ZoneId], row.Shift, row.Products, row.Equipment, confirmed, cleaned, isComplete, row.Repeats,
                row.RepeatsRoundId);
        });
    }

    private static CleaningRoundState StateOf(InspectionRoundState state, bool isComplete, CleaningVerdict? verdict) =>
        state switch
        {
            InspectionRoundState.Waiting => CleaningRoundState.Waiting,
            InspectionRoundState.InProgress => CleaningRoundState.InProgress,
            InspectionRoundState.Late => CleaningRoundState.Late,
            InspectionRoundState.Missed => CleaningRoundState.Missed,
            InspectionRoundState.Finished => (verdict, isComplete) switch
            {
                (CleaningVerdict.CleanAgain, _) => CleaningRoundState.SentBack,

                // The word of the supervisor does not make a place clean that nobody was at.
                (_, false) => CleaningRoundState.Incomplete,
                (CleaningVerdict.Accepted, true) => CleaningRoundState.Accepted,
                _ => CleaningRoundState.AwaitingCheck,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };
}
