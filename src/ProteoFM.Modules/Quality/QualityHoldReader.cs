using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Quality;

/// <summary>
/// Reads the held batches. Whoever sees a finding of the inspection sees the case, and so does whoever sees the work that
/// sets the batch apart. Cases of sensitive work stay hidden with that work.
/// </summary>
public sealed class QualityHoldReader(
    ProteoDbContext context, OrganizationAccess access, FindingReader findings, WorkOrderReader workOrders)
{
    /// <summary>The oldest first, because it has waited the longest.</summary>
    public Task<Page<QualityHoldItem>> ListAsync(
        ActiveSession active, QualityHoldFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = Matching(Visible(grants, active.UserId), filter).AsNoTracking();
            var total = await rows.CountAsync(token);
            var found = await rows.OrderBy(row => row.OpenedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<QualityHoldItem>(await ToItemsAsync(found, grants, active.UserId, token), total);
        }, cancellationToken);
    }

    public Task<QualityHoldDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) => await DescribeAsync(
                await FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);
    }

    internal async Task<QualityHold> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await Visible(grants, userId).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw QualityHoldRefusals.NotFound();

    /// <summary>Whoever plans at the site, decides there, or has the work that sets the batch apart.</summary>
    internal async Task<bool> MayConfirmAsync(
        QualityHold row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId)
        || AccessRules.IsAllowed(grants, Permission.DecideQualityHolds, row.FacilityId)
        || await context.WorkOrders.WithinTypes(context, userId).AnyAsync(
            work => work.Id == row.IsolationWorkOrderId && context.Memberships.Any(
                member => member.UserId == userId && member.Id == work.AssigneeId), cancellationToken);

    internal async Task<QualityHoldDetails> DescribeAsync(
        QualityHold row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var found = await findings.Visible(grants, userId).AsNoTracking()
            .Where(finding => finding.InspectionId == row.InspectionId).OrderBy(finding => finding.Id)
            .ToListAsync(cancellationToken);
        return new QualityHoldDetails(
            (await ToItemsAsync([row], grants, userId, cancellationToken))[0],
            await findings.ToItemsAsync(found, grants, userId, cancellationToken));
    }

    private IQueryable<QualityHold> Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var seen = findings.Visible(grants, userId);
        var works = workOrders.Visible(grants, userId);
        return context.QualityHolds.Where(row => seen.Any(finding => finding.InspectionId == row.InspectionId)
            || works.Any(work => work.Id == row.IsolationWorkOrderId));
    }

    private IQueryable<QualityHold> Matching(IQueryable<QualityHold> rows, QualityHoldFilter filter)
    {
        if (filter.FacilityId is { } facilityId)
        {
            rows = rows.Where(row => row.FacilityId == facilityId);
        }

        if (filter.InspectionId is { } inspectionId)
        {
            rows = rows.Where(row => row.InspectionId == inspectionId);
        }

        var decisions = context.QualityHoldDecisions;
        return filter.State switch
        {
            null => rows,
            QualityHoldState.Open => rows.Where(row => !decisions.Any(decision => decision.HoldId == row.Id)),
            QualityHoldState.Released => rows.Where(row => decisions.Any(
                decision => decision.HoldId == row.Id && decision.Outcome == HoldOutcome.Released)),
            QualityHoldState.Rejected => rows.Where(row => decisions.Any(
                decision => decision.HoldId == row.Id && decision.Outcome == HoldOutcome.Rejected)),
            _ => throw new ArgumentOutOfRangeException(nameof(filter), filter.State, "The state is unknown."),
        };
    }

    private async Task<IReadOnlyList<QualityHoldItem>> ToItemsAsync(
        IReadOnlyCollection<QualityHold> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToList();
        var isolations = await context.QualityHoldIsolations.AsNoTracking().Where(entry => ids.Contains(entry.HoldId))
            .ToDictionaryAsync(entry => entry.HoldId, cancellationToken);
        var decisions = await context.QualityHoldDecisions.AsNoTracking().Where(entry => ids.Contains(entry.HoldId))
            .ToDictionaryAsync(entry => entry.HoldId, cancellationToken);
        var userIds = isolations.Values.Select(entry => entry.ConfirmedBy)
            .Concat(decisions.Values.Select(entry => entry.DecidedBy)).ToList();
        var names = await context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        var facilityIds = rows.Select(row => row.FacilityId).ToList();
        var facilities = await context.Facilities.AsNoTracking().Where(facility => facilityIds.Contains(facility.Id))
            .ToDictionaryAsync(facility => facility.Id, cancellationToken);
        var workIds = rows.Select(row => row.IsolationWorkOrderId).OfType<Guid>().ToList();

        // Sensitive work is named without its details. Work of a hidden type is not named at all.
        var works = await context.WorkOrders.AsNoTracking().WithinTypes(context, userId)
            .Where(work => workIds.Contains(work.Id)).ToDictionaryAsync(work => work.Id, cancellationToken);
        var openable = await workOrders.Visible(grants, userId).Where(work => workIds.Contains(work.Id))
            .Select(work => work.Id).ToListAsync(cancellationToken);
        var teamIds = works.Values.Select(work => work.TeamId).ToList();
        var teams = await context.Teams.Where(team => teamIds.Contains(team.Id))
            .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);
        var items = new List<QualityHoldItem>();
        foreach (var row in rows)
        {
            var isolation = isolations.GetValueOrDefault(row.Id);
            var decision = decisions.GetValueOrDefault(row.Id);
            var facility = facilities[row.FacilityId];
            items.Add(new QualityHoldItem(
                row.Id, StateOf(decision), row.FacilityId, facility.Name, facility.TimeZone, row.InspectionId, row.Product,
                row.Batch, row.IsolationWorkOrderId is { } workId ? Describe(works.GetValueOrDefault(workId)) : null, row.OpenedAt,
                isolation is null
                    ? null
                    : new HoldIsolationItem(
                        isolation.Place, isolation.Note, names.GetValueOrDefault(isolation.ConfirmedBy), isolation.ConfirmedAt),
                decision is null
                    ? null
                    : new HoldDecisionItem(
                        decision.Outcome, decision.Reason, names.GetValueOrDefault(decision.DecidedBy), decision.DecidedAt),
                decision is null && isolation is null && await MayConfirmAsync(row, grants, userId, cancellationToken),
                decision is null && AccessRules.IsAllowed(grants, Permission.DecideQualityHolds, row.FacilityId)));
        }

        return items;

        FindingWork? Describe(WorkOrder? work) => work is null ? null : new(
            work.Number, work.Status, work.TeamId is { } team ? teams[team] : null,
            openable.Contains(work.Id) ? new FindingWorkDetails(work.Id, work.Title) : null);
    }

    private static QualityHoldState StateOf(QualityHoldDecision? decision) => decision?.Outcome switch
    {
        null => QualityHoldState.Open,
        HoldOutcome.Released => QualityHoldState.Released,
        HoldOutcome.Rejected => QualityHoldState.Rejected,
        _ => throw new ArgumentOutOfRangeException(nameof(decision), decision!.Outcome, "The outcome is unknown."),
    };
}
