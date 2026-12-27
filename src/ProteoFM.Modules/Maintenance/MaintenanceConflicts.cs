using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <summary>What two plans need at the same time.</summary>
public enum MaintenanceConflictKind
{
    Asset,
    Assignee,
    Team,
}

/// <param name="Kind">What both need.</param>
/// <param name="PlanId">
/// The other plan. It can be in a site that the person does not see, or have sensitive work. Then the title is empty too.
/// </param>
/// <param name="Title">The title of the other plan.</param>
/// <param name="DueAt">When the maintenance of this plan starts.</param>
/// <param name="OtherDueAt">When the maintenance of the other plan starts.</param>
/// <param name="OtherEndsAt">When it ends.</param>
public sealed record MaintenanceConflict(
    MaintenanceConflictKind Kind, Guid? PlanId, string? Title, DateTimeOffset DueAt, DateTimeOffset OtherDueAt,
    DateTimeOffset OtherEndsAt);

/// <summary>The time that one maintenance takes, from its target to the end of its duration.</summary>
/// <param name="PeriodOn">The period it belongs to.</param>
/// <param name="Start">The target.</param>
/// <param name="End">The target plus the duration.</param>
public sealed record MaintenanceWindow(DateOnly PeriodOn, DateTimeOffset Start, DateTimeOffset End);

/// <summary>
/// Finds plans that need the same asset, person or team at the same time. It looks 366 days ahead, from now or from the
/// first coming period when that is later. Work that is made already counts with the asset, person, team and estimate of
/// its work order, also when its plan is suspended. Whoever acts on the result holds the organization, so that two plans
/// cannot be published at the same moment.
/// </summary>
public sealed class MaintenanceConflicts(ProteoDbContext context, TimeProvider clock)
{
    internal static readonly TimeSpan Reach = TimeSpan.FromDays(366);
    private const int Most = 20;

    /// <summary>The conflicts of all coming periods of a revision. A suspended plan comes back with its open work too.</summary>
    /// <param name="isShown">
    /// The person reads the result. Then the sensitive work of others is left out of the plan itself, because the time of such
    /// a conflict would tell when that work is due. A check takes it along, because it answers with one code for everything.
    /// </param>
    internal async Task<IReadOnlyList<MaintenanceConflict>> FindAsync(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods, Guid userId, bool isShown,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var schedule = revision.ToSchedule();
        var first = periods.Coming(schedule).Select(period => period.At).FirstOrDefault(now);
        List<Claim> claims = [ClaimOf(plan, revision, periods, now, (first > now ? first : now) + Reach)];
        if (plan.SuspendedAt is not null)
        {
            var own = await ReadClaimsAsync(
                OpenWork().Where(row => row.Occurrence.PlanId == plan.Id), userId, cancellationToken);
            claims.AddRange(own.Where(claim => !isShown || !claim.IsHidden));
        }

        return await FindAsync(plan.Id, claims, userId, now, cancellationToken);
    }

    /// <summary>The conflicts of one moved period, also with the other periods of its own plan.</summary>
    /// <param name="work">The work of the period, when it is made already.</param>
    internal async Task<IReadOnlyList<MaintenanceConflict>> FindAsync(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods, DateOnly periodOn,
        DateTimeOffset target, WorkOrder? work, Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var estimate = work?.EstimateMinutes ?? revision.EstimateMinutes;
        var moved = new Claim(
            plan.Id, revision.Title, work is null ? NeedOf(plan, revision) : new(work.AssetId, work.AssigneeId, work.TeamId),
            [WindowOf(periodOn, target, estimate)]);
        var coming = ClaimOf(plan, revision, periods, now, moved.Windows[0].End);
        List<Claim> own =
        [
            coming with { Windows = [.. coming.Windows.Where(window => window.PeriodOn != periodOn)] },
            .. await ReadClaimsAsync(
                OpenWork().Where(row => row.Occurrence.PlanId == plan.Id && row.Occurrence.PeriodOn != periodOn),
                userId, cancellationToken),
        ];
        return
        [
            .. own.SelectMany(other => Compare(moved, other)),
            .. await FindAsync(plan.Id, [moved], userId, now, cancellationToken),
        ];
    }

    /// <summary>Joins the pairs of two sorted lists. The windows of the second list are equally long, so their ends are sorted too.</summary>
    public static IEnumerable<(MaintenanceWindow One, MaintenanceWindow Other)> Overlaps(
        IReadOnlyList<MaintenanceWindow> ones, IReadOnlyList<MaintenanceWindow> others)
    {
        ArgumentNullException.ThrowIfNull(ones);
        ArgumentNullException.ThrowIfNull(others);
        var first = 0;
        foreach (var one in ones)
        {
            while (first < others.Count && others[first].End <= one.Start)
            {
                first++;
            }

            for (var index = first; index < others.Count && others[index].Start < one.End; index++)
            {
                yield return (one, others[index]);
            }
        }
    }

    internal static void Refuse(IReadOnlyList<MaintenanceConflict> conflicts)
    {
        if (conflicts.Count > 0)
        {
            throw new RejectedException(RejectionKind.Conflict, "maintenance.conflict");
        }
    }

    /// <summary>Compares the claims with those of every other plan.</summary>
    private async Task<IReadOnlyList<MaintenanceConflict>> FindAsync(
        Guid planId, IReadOnlyList<Claim> claims, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var windows = claims.SelectMany(claim => claim.Windows).ToList();
        if (windows.Count == 0)
        {
            return [];
        }

        var last = windows.Max(window => window.End);
        var assets = claims.Select(claim => claim.Need.AssetId).OfType<Guid>().Distinct().ToList();
        var people = claims.Select(claim => claim.Need.AssigneeId).OfType<Guid>().Distinct().ToList();
        var teams = claims.Select(claim => claim.Need.TeamId).OfType<Guid>().Distinct().ToList();
        var others = await context.MaintenancePlans.AsNoTracking()
            .Where(other => other.Id != planId && other.SuspendedAt == null)
            .Join(
                context.CurrentRevisions().AsNoTracking(), other => other.Id, current => current.PlanId,
                (other, current) => new { Plan = other, Revision = current })
            .Where(pair => assets.Contains(pair.Plan.AssetId)
                || (pair.Revision.AssigneeId != null && people.Contains(pair.Revision.AssigneeId.Value))
                || (pair.Revision.TeamId != null && teams.Contains(pair.Revision.TeamId.Value)))
            .OrderBy(pair => pair.Plan.Id).ToListAsync(cancellationToken);
        var ids = others.ConvertAll(pair => pair.Plan.Id);
        var rows = (await context.OpenOccurrences().AsNoTracking().Where(row => ids.Contains(row.PlanId))
            .ToListAsync(cancellationToken)).ToLookup(row => row.PlanId);
        var made = await ReadClaimsAsync(
            OpenWork().Where(row => row.Occurrence.PlanId != planId
                && ((row.Work.AssetId != null && assets.Contains(row.Work.AssetId.Value))
                    || (row.Work.AssigneeId != null && people.Contains(row.Work.AssigneeId.Value))
                    || (row.Work.TeamId != null && teams.Contains(row.Work.TeamId.Value)))),
            userId, cancellationToken);
        return
        [
            .. others.Select(pair => ClaimOf(pair.Plan, pair.Revision, new(pair.Plan, rows[pair.Plan.Id]), now, last))
                .Concat(made).SelectMany(other => claims.SelectMany(claim => Compare(claim, other)))
                .OrderBy(row => row.DueAt).ThenBy(row => row.PlanId).Take(Most),
        ];
    }

    private static IEnumerable<MaintenanceConflict> Compare(Claim claim, Claim other) =>
        claim.Need.SharedWith(other.Need) is { } kind
            ? Overlaps(claim.Windows, other.Windows).Take(Most).Select(pair => new MaintenanceConflict(
                kind, other.PlanId, other.Title, pair.One.Start, pair.Other.Start, pair.Other.End))
            : [];

    private static Claim ClaimOf(
        MaintenancePlan plan, MaintenancePlanRevision revision, MaintenancePeriods periods, DateTimeOffset now,
        DateTimeOffset until) => new(plan.Id, revision.Title, NeedOf(plan, revision),
    [
        .. periods.Coming(revision.ToSchedule()).TakeWhile(period => period.At < until)
            .Select(period => WindowOf(period.On, period.At, revision.EstimateMinutes))
            .Concat(periods.Moved.Select(row => WindowOf(row.PeriodOn, row.DueAt, revision.EstimateMinutes)))
            .Where(window => window.End > now).OrderBy(window => window.Start),
    ]);

    private static Need NeedOf(MaintenancePlan plan, MaintenancePlanRevision revision) =>
        new(plan.AssetId, revision.AssigneeId, revision.TeamId);

    private static MaintenanceWindow WindowOf(DateOnly periodOn, DateTimeOffset due, int minutes) =>
        new(periodOn, due, due.AddMinutes(minutes));

    /// <summary>Work that is made already still needs its time, whatever happens to its plan.</summary>
    private IQueryable<MadeWork> OpenWork() =>
        from row in context.MaintenanceOccurrences.AsNoTracking()
        join work in context.WorkOrders.AsNoTracking() on row.WorkOrderId equals work.Id
        join revision in context.MaintenancePlanRevisions.AsNoTracking() on row.RevisionId equals revision.Id
        where work.Status != WorkOrderStatus.Closed && work.Status != WorkOrderStatus.Cancelled
            && work.Status != WorkOrderStatus.Rejected
        select new MadeWork { Occurrence = row, Work = work, Revision = revision };

    /// <summary>Work that is hidden from the person still needs its time, but nobody learns which plan it belongs to.</summary>
    private async Task<IReadOnlyList<Claim>> ReadClaimsAsync(
        IQueryable<MadeWork> made, Guid userId, CancellationToken cancellationToken)
    {
        var known = context.WorkOrders.Within(context, userId);
        var rows = await made.Select(row => new
        {
            row.Occurrence.PlanId,
            row.Occurrence.PeriodOn,
            row.Revision.Title,
            row.Work.AssetId,
            row.Work.AssigneeId,
            row.Work.TeamId,
            DueAt = row.Work.DueAt ?? row.Occurrence.DueAt,
            Minutes = row.Work.EstimateMinutes ?? row.Revision.EstimateMinutes,
            IsKnown = known.Any(work => work.Id == row.Work.Id),
        }).ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new Claim(
            row.IsKnown ? row.PlanId : null, row.IsKnown ? row.Title : null, new(row.AssetId, row.AssigneeId, row.TeamId),
            [WindowOf(row.PeriodOn, row.DueAt, row.Minutes)]));
    }

    private sealed record Need(Guid? AssetId, Guid? AssigneeId, Guid? TeamId)
    {
        /// <returns>What both need, or null.</returns>
        public MaintenanceConflictKind? SharedWith(Need other) =>
            AssetId is not null && AssetId == other.AssetId ? MaintenanceConflictKind.Asset
            : AssigneeId is not null && AssigneeId == other.AssigneeId ? MaintenanceConflictKind.Assignee
            : TeamId is not null && TeamId == other.TeamId ? MaintenanceConflictKind.Team
            : null;
    }

    /// <summary>What a plan needs at some times.</summary>
    /// <param name="PlanId">The plan, or null for work that is hidden from the person.</param>
    /// <param name="Windows">All equally long, in order.</param>
    private sealed record Claim(Guid? PlanId, string? Title, Need Need, IReadOnlyList<MaintenanceWindow> Windows)
    {
        public bool IsHidden => PlanId is null;
    }

    private sealed class MadeWork
    {
        public required MaintenanceOccurrence Occurrence { get; init; }

        public required WorkOrder Work { get; init; }

        public required MaintenancePlanRevision Revision { get; init; }
    }
}
