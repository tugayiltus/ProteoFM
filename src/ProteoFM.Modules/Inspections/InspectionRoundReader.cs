using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Shows a round to whoever plans work in its facility, and to the people who are responsible in it.</summary>
public sealed class InspectionRoundReader(
    ProteoDbContext context, OrganizationAccess access, InspectionStops stops, TimeProvider clock)
{
    public Task<InspectionRoundDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
                await DescribeAsync(await FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);
    }

    /// <summary>The latest first. Rounds of cleaning and patrols have lists of their own.</summary>
    public Task<Page<InspectionRoundItem>> ListAsync(
        ActiveSession active, InspectionRoundFilter filter, PageRequest page, CancellationToken cancellationToken) =>
        ListAsync(
            active, filter,
            rows => rows.Where(row => !context.CleaningRounds.Any(cleaning => cleaning.RoundId == row.Id)
                && !context.PatrolRounds.Any(patrol => patrol.RoundId == row.Id)),
            static (items, _) => Task.FromResult(items), page, cancellationToken);

    /// <param name="narrow">Which kind of rounds the list has.</param>
    /// <param name="describe">Makes the items of the answer inside the same transaction, in the same order.</param>
    internal Task<Page<TItem>> ListAsync<TItem>(
        ActiveSession active, InspectionRoundFilter filter, Func<IQueryable<InspectionRound>, IQueryable<InspectionRound>> narrow,
        Func<List<InspectionRoundItem>, CancellationToken, Task<List<TItem>>> describe, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = narrow(InState(Visible(grants, active.UserId), filter.State)).AsNoTracking()
                .Where(row => (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                    && (filter.ProgramId == null || row.ProgramId == filter.ProgramId));
            if (filter.Mine)
            {
                var mine = context.MembershipsOf(active.UserId);
                rows = rows.Where(row => context.InspectionRoundCheckpoints.Any(
                    one => one.RoundId == row.Id && mine.Any(id => id == one.AssigneeId)));
            }

            var total = await rows.CountAsync(token);
            var found = await rows.OrderByDescending(row => row.StartsAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<TItem>(await describe(await ToItemsAsync(found, token), token), total);
        }, cancellationToken);
    }

    internal async Task<InspectionRound> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await Visible(grants, userId).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw InspectionRefusals.NotFound();

    /// <summary>The first checkpoint that is not settled.</summary>
    internal async Task<InspectionRoundCheckpoint?> FindNextAsync(Guid roundId, CancellationToken cancellationToken) =>
        await context.InspectionRoundCheckpoints.Where(row => row.RoundId == roundId && row.Outcome == null
            && !context.Inspections.Any(
                inspection => inspection.RoundCheckpointId == row.Id && inspection.Status == InspectionStatus.HandedIn))
            .OrderBy(row => row.Position).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Only the person whom the checkpoint names, as long as they are a technician of the facility.</summary>
    internal async Task<bool> IsResponsibleAsync(
        InspectionRoundCheckpoint checkpoint, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        CancellationToken cancellationToken) =>
        AssignmentRules.IsTechnician(grants, checkpoint.FacilityId)
        && await context.MembershipsOf(userId).AnyAsync(id => id == checkpoint.AssigneeId, cancellationToken);

    internal async Task<InspectionRoundDetails> DescribeAsync(
        InspectionRound row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var item = (await ToItemsAsync([row], cancellationToken)).Single();
        var checkpoints = await context.InspectionRoundCheckpoints.AsNoTracking().Where(one => one.RoundId == row.Id)
            .OrderBy(one => one.Position).ToListAsync(cancellationToken);
        var ids = checkpoints.ConvertAll(one => (Guid?)one.Id);
        var inspections = await context.Inspections
            .Where(one => ids.Contains(one.RoundCheckpointId) && one.Status != InspectionStatus.Cancelled)
            .Select(one => new { one.RoundCheckpointId, one.Id, one.Status, one.Score, one.IsNonconforming })
            .ToDictionaryAsync(one => one.RoundCheckpointId!.Value, cancellationToken);
        var versionIds = checkpoints.ConvertAll(one => one.ProcedureVersionId);
        var versions = await context.PublishedProcedures.Where(version => versionIds.Contains(version.Id))
            .Select(version => new { version.Id, Bound = new BoundProcedure(version.ProcedureId, version.Number, version.Title) })
            .ToDictionaryAsync(version => version.Id, version => version.Bound, cancellationToken);
        var userIds = checkpoints.Select(one => one.OutcomeBy).Append(row.CreatedBy).OfType<Guid>().Distinct().ToList();
        var names = await context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        var labels = await stops.DescribeAsync(
            row.FacilityId,
            checkpoints.ConvertAll(one => new InspectionStop(one.LocationId, one.AssetId, one.AssigneeId)), cancellationToken);

        var isOver = item.State is InspectionRoundState.Finished or InspectionRoundState.Missed;
        var next = isOver ? null : await FindNextAsync(row.Id, cancellationToken);
        var isResponsible = next is not null && await IsResponsibleAsync(next, grants, userId, cancellationToken);
        var plans = AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId);
        return new InspectionRoundDetails(
            row.Id, item, next?.Id,
            [
                .. checkpoints.Zip(labels, (one, label) =>
                {
                    var inspection = inspections.GetValueOrDefault(one.Id);
                    var isNext = one.Id == next?.Id;
                    return new RoundCheckpointItem(
                        one.Id, one.Position, label.Path, label.Asset, one.Hint, versions[one.ProcedureVersionId],
                        label.AssigneeName, inspection?.Id, inspection?.Status, inspection?.Score, inspection?.IsNonconforming,
                        one.Outcome, one.OutcomeReason,
                        one.OutcomeBy is { } outcomeBy ? names.GetValueOrDefault(outcomeBy) : null, one.OutcomeAt,
                        isNext && isResponsible && inspection is null, isNext && (isResponsible || plans));
                }),
            ],
            row.CreatedBy is { } createdBy ? names.GetValueOrDefault(createdBy) : null, row.CreatedAt);
    }

    internal IQueryable<InspectionRound> Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var seen = InspectionSight.Of(grants);
        var mine = context.MembershipsOf(userId);
        return context.InspectionRounds.Where(row => seen.PlansAll || seen.PlannedIds.Contains(row.FacilityId)
            || ((seen.SeesAll || seen.SeenIds.Contains(row.FacilityId))
                && context.InspectionRoundCheckpoints.Any(
                    one => one.RoundId == row.Id && mine.Any(id => id == one.AssigneeId))));
    }

    private IQueryable<InspectionRound> InState(IQueryable<InspectionRound> rows, InspectionRoundState? state)
    {
        var now = clock.GetUtcNow();
        return state switch
        {
            null => rows,
            InspectionRoundState.Waiting => rows.Where(row => row.StartedAt == null && row.DueAt > now),
            InspectionRoundState.InProgress => rows.Where(row => row.StartedAt != null && row.FinishedAt == null),
            InspectionRoundState.Late => rows.Where(
                row => row.StartedAt != null && row.FinishedAt == null && row.DueAt <= now),
            InspectionRoundState.Finished => rows.Where(row => row.FinishedAt != null),
            InspectionRoundState.Missed => rows.Where(row => row.StartedAt == null && row.DueAt <= now),
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };
    }

    private static InspectionRoundState StateOf(InspectionRound row, DateTimeOffset now) => row switch
    {
        { FinishedAt: not null } => InspectionRoundState.Finished,
        { StartedAt: null } => row.IsMissed(now) ? InspectionRoundState.Missed : InspectionRoundState.Waiting,
        _ => row.DueAt <= now ? InspectionRoundState.Late : InspectionRoundState.InProgress,
    };

    private async Task<List<InspectionRoundItem>> ToItemsAsync(
        List<InspectionRound> rows, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var counts = await context.InspectionRoundCheckpoints.Where(row => ids.Contains(row.RoundId))
            .GroupBy(row => row.RoundId).Select(group => new
            {
                group.Key,
                All = group.Count(),
                Settled = group.Count(row => row.Outcome != null || context.Inspections.Any(
                    one => one.RoundCheckpointId == row.Id && one.Status == InspectionStatus.HandedIn)),
            }).ToDictionaryAsync(group => group.Key, cancellationToken);
        var programIds = rows.ConvertAll(row => row.ProgramId);
        var programs = await context.InspectionPrograms.Where(row => programIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var facilityIds = rows.ConvertAll(row => row.FacilityId);
        var facilities = await context.Facilities.Where(row => facilityIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Name, row.TimeZone }).ToDictionaryAsync(row => row.Id, cancellationToken);
        var teamIds = rows.Select(row => row.TeamId).OfType<Guid>().ToList();
        var teams = await context.Teams.Where(row => teamIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var now = clock.GetUtcNow();
        return rows.ConvertAll(row => new InspectionRoundItem(
            row.Id, row.ProgramId, programs[row.ProgramId], row.FacilityId, facilities[row.FacilityId].Name,
            row.TeamId is { } teamId ? teams[teamId] : null, facilities[row.FacilityId].TimeZone, StateOf(row, now),
            row.PeriodOn, row.StartsAt, row.DueAt, row.StartedAt, row.FinishedAt, counts[row.Id].All, counts[row.Id].Settled,
            row.Score, row.IsNonconforming));
    }
}
