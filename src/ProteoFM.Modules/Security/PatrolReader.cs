using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>Shows the patrols to everybody who sees the round underneath.</summary>
public sealed class PatrolReader(ProteoDbContext context, OrganizationAccess access, InspectionRoundReader rounds)
{
    /// <summary>The latest first.</summary>
    public Task<Page<PatrolItem>> ListAsync(
        ActiveSession active, InspectionRoundFilter filter, PageRequest page, CancellationToken cancellationToken) =>
        rounds.ListAsync(
            active, filter, rows => rows.Where(row => context.PatrolRounds.Any(one => one.RoundId == row.Id)), ToItemsAsync,
            page, cancellationToken);

    public Task<PatrolDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
            {
                var round = await rounds.FindAsync(grants, active.UserId, id, token);
                return await DescribeAsync(await rounds.DescribeAsync(round, grants, active.UserId, token), token);
            },
            cancellationToken);
    }

    internal async Task<PatrolDetails> DescribeAsync(InspectionRoundDetails round, CancellationToken cancellationToken)
    {
        if (!await context.PatrolRounds.AnyAsync(row => row.RoundId == round.Id, cancellationToken))
        {
            throw InspectionRefusals.NotFound();
        }

        var item = (await ToItemsAsync([round.Item], cancellationToken)).Single();
        var ids = round.Checkpoints.Select(stop => stop.Id).ToList();
        var visits = await context.PatrolVisits.AsNoTracking().Where(row => ids.Contains(row.CheckpointId))
            .ToDictionaryAsync(row => row.CheckpointId, cancellationToken);
        var misses = await context.PatrolMisses.AsNoTracking().Where(row => ids.Contains(row.CheckpointId))
            .ToDictionaryAsync(row => row.CheckpointId, cancellationToken);
        var userIds = visits.Values.Select(row => row.VisitedBy).Distinct().ToList();
        var names = await context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        return new PatrolDetails(
            round.Id, item, round.NextCheckpointId,
            [
                .. round.Checkpoints.Select(stop =>
                {
                    var visit = visits.GetValueOrDefault(stop.Id);
                    var miss = misses.GetValueOrDefault(stop.Id);
                    return new PatrolPointItem(
                        stop, visit?.VisitedAt, visit is null ? null : names.GetValueOrDefault(visit.VisitedBy), miss?.Reason,
                        miss?.RaisedAt);
                }),
            ],
            round.CreatedByName, round.CreatedAt);
    }

    private async Task<List<PatrolItem>> ToItemsAsync(List<InspectionRoundItem> items, CancellationToken cancellationToken)
    {
        var ids = items.ConvertAll(item => item.Id);
        var shifts = await context.PatrolRounds.Where(row => ids.Contains(row.RoundId))
            .ToDictionaryAsync(row => row.RoundId, row => row.Shift, cancellationToken);
        var stops = await context.InspectionRoundCheckpoints.Where(stop => ids.Contains(stop.RoundId))
            .GroupBy(stop => stop.RoundId).Select(group => new
            {
                group.Key,
                Visited = group.Count(stop => context.PatrolVisits.Any(row => row.CheckpointId == stop.Id)),
                Missed = group.Count(stop => context.PatrolMisses.Any(row => row.CheckpointId == stop.Id)),
            }).ToDictionaryAsync(group => group.Key, cancellationToken);
        return items.ConvertAll(
            item => new PatrolItem(item.Id, item, shifts[item.Id], stops[item.Id].Visited, stops[item.Id].Missed));
    }
}
