using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Shows a program to whoever plans work in its facility, and to the people who are responsible in it.</summary>
public sealed class InspectionProgramReader(ProteoDbContext context, OrganizationAccess access, InspectionStops stops)
{
    /// <summary>By name. Programs of cleaning and patrol routes have lists of their own.</summary>
    public Task<Page<InspectionProgramItem>> ListAsync(
        ActiveSession active, Guid? facilityId, PageRequest page, CancellationToken cancellationToken) =>
        ListAsync(
            active, facilityId,
            rows => rows.Where(row => !context.CleaningPrograms.Any(cleaning => cleaning.ProgramId == row.Id)
                && !context.PatrolPrograms.Any(patrol => patrol.ProgramId == row.Id)),
            static (items, _) => Task.FromResult(items), page, cancellationToken);

    /// <param name="narrow">Which kind of programs the list has.</param>
    /// <param name="describe">Makes the items of the answer inside the same transaction, in the same order.</param>
    internal Task<Page<TItem>> ListAsync<TItem>(
        ActiveSession active, Guid? facilityId, Func<IQueryable<InspectionProgram>, IQueryable<InspectionProgram>> narrow,
        Func<List<InspectionProgramItem>, CancellationToken, Task<List<TItem>>> describe, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = narrow(Visible(grants, active.UserId)).AsNoTracking()
                .Where(row => facilityId == null || row.FacilityId == facilityId);
            var found = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size)
                .ToListAsync(token);
            return new Page<TItem>(
                await describe(await ToItemsAsync(found, token), token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<InspectionProgramDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
                await DescribeAsync(await FindAsync(grants, active.UserId, id, token), grants, token),
            cancellationToken);
    }

    internal async Task<InspectionProgram> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await Visible(grants, userId).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw InspectionRefusals.NotFound();

    internal async Task<InspectionProgramDetails> DescribeAsync(
        InspectionProgram row, IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        var item = (await ToItemsAsync([row], cancellationToken)).Single();
        var checkpoints = await context.ReadCheckpointsAsync(row.Id, cancellationToken);
        var titles = await context.NewestVersions([.. checkpoints.Select(one => one.ProcedureId).Distinct()])
            .Select(version => new { version.ProcedureId, version.Title })
            .ToDictionaryAsync(version => version.ProcedureId, version => version.Title, cancellationToken);
        var labels = await stops.DescribeAsync(
            row.FacilityId,
            checkpoints.ConvertAll(one => new InspectionStop(one.LocationId, one.AssetId, one.AssigneeId)), cancellationToken);
        var plans = AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId);
        return new InspectionProgramDetails(
            row.Id, row.Version, item,
            new InspectionProgramTerms(
                row.Name, row.TeamId, row.Unit, row.Every, row.StartsOn, row.EndsOn, row.LocalMinute, row.TimeZone, row.Months,
                row.SkippedDays, row.WindowMinutes, row.IsActive,
                checkpoints.ConvertAll(one => new ProgramCheckpoint(
                    one.LocationId, one.AssetId, one.ProcedureId, one.AssigneeId, one.Hint))),
            [
                .. checkpoints.Zip(labels, (one, label) => new ProgramCheckpointLabel(
                    label.Path, label.Asset, titles.GetValueOrDefault(one.ProcedureId), label.AssigneeName)),
            ],
            row.CreatedAt, plans, plans || AssignmentRules.IsTechnician(grants, row.FacilityId));
    }

    private IQueryable<InspectionProgram> Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var seen = InspectionSight.Of(grants);
        var mine = context.MembershipsOf(userId);
        return context.InspectionPrograms.Where(row => seen.PlansAll || seen.PlannedIds.Contains(row.FacilityId)
            || ((seen.SeesAll || seen.SeenIds.Contains(row.FacilityId))
                && context.InspectionProgramCheckpoints.Any(
                    one => one.ProgramId == row.Id && mine.Any(id => id == one.AssigneeId))));
    }

    private async Task<List<InspectionProgramItem>> ToItemsAsync(
        List<InspectionProgram> rows, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var counts = await context.InspectionProgramCheckpoints.Where(row => ids.Contains(row.ProgramId))
            .GroupBy(row => row.ProgramId).Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var facilityIds = rows.ConvertAll(row => row.FacilityId);
        var facilities = await context.Facilities.Where(row => facilityIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var teamIds = rows.Select(row => row.TeamId).OfType<Guid>().ToList();
        var teams = await context.Teams.Where(row => teamIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return rows.ConvertAll(row => new InspectionProgramItem(
            row.Id, row.Name, row.FacilityId, facilities[row.FacilityId],
            row.TeamId is { } teamId ? teams[teamId] : null, row.Unit, row.Every, row.StartsOn, row.EndsOn, row.LocalMinute,
            row.TimeZone, row.WindowMinutes, row.IsActive, counts.GetValueOrDefault(row.Id), row.NextAt));
    }
}
