using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

public sealed record NewIntervalProposal([property: System.Text.Json.Serialization.JsonRequired] Guid PlanId);

/// <param name="Version">The version of the proposal that the person saw.</param>
/// <param name="Reason">Why it is accepted or rejected.</param>
public sealed record IntervalDecision(
    [property: System.Text.Json.Serialization.JsonRequired] int Version, string Reason);

public sealed record IntervalProposalFilter(Guid? FacilityId, Guid? AssetId, Guid? PlanId, IntervalProposalState? State);

/// <summary>A plan as it is or as it would be. The figures are those of a year.</summary>
public sealed record IntervalSide(RecurrenceUnit Unit, int Every, int WorkMinutes, int DowntimeMinutes);

/// <summary>The cost of a year in one currency.</summary>
public sealed record ProposalCost(string Currency, decimal Present, decimal Proposed);

/// <param name="PlanVersion">The version of the plan that the figures rest on.</param>
/// <param name="Reason">Why the confidence is what it is.</param>
/// <param name="From">The start of the period that was looked at.</param>
/// <param name="Until">Its end.</param>
/// <param name="Failures">The unplanned downtimes that began in the period.</param>
/// <param name="Costs">
/// Worked out for the person who reads, so two people can get different sums. Null for a person who may not see costs.
/// </param>
/// <param name="IsWithoutLabour">Labour was left out of the costs, because the person may not read its rate.</param>
public sealed record IntervalProposalItem(
    Guid Id, Guid PlanId, int PlanVersion, AssetReference Asset, Guid FacilityId, string Method, int MethodVersion,
    RiskConfidence Confidence, RiskReason Reason, DateTimeOffset From, DateTimeOffset Until, int Failures,
    IntervalSide Present, IntervalSide Proposed, IReadOnlyList<ProposalCost>? Costs, bool IsWithoutLabour,
    IntervalProposalState State, string? DecisionReason, string? DecidedBy, DateTimeOffset? DecidedAt, string? CreatedBy,
    DateTimeOffset CreatedAt, int Version);

/// <summary>Proposes other intervals for plans. Only a person with the right to change the plan can take one over.</summary>
public sealed class IntervalProposalService(
    ProteoDbContext context, OrganizationAccess access, MaintenanceReader plans, MaintenancePlanService planning,
    MaintenanceNames names, RiskHistory history, CostReader costs, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const double DaysOfYear = 365;
    private const int MonthsOfYear = 12;
    private const int DecimalsOfMoney = 2;

    public Task<Page<IntervalProposalItem>> ListAsync(
        ActiveSession active, IntervalProposalFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return ReadAsync(active, async (scope, grants, token) =>
        {
            var seen = plans.Within(scope, filter.FacilityId, filter.AssetId);
            var rows = context.IntervalProposals.AsNoTracking().Where(row => seen.Any(plan => plan.Id == row.PlanId)
                && (filter.PlanId == null || row.PlanId == filter.PlanId)
                && (filter.State == null || row.State == filter.State));
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<IntervalProposalItem>(
                await DescribeAsync(found, active, grants, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<IntervalProposalItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        ReadAsync(active, async (scope, grants, token) =>
        {
            var seen = plans.Within(scope);
            var row = await context.IntervalProposals.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == id && seen.Any(plan => plan.Id == row.PlanId), token)
                ?? throw NotFound();
            return (await DescribeAsync([row], active, grants, token))[0];
        }, cancellationToken);

    public async Task<IntervalProposalItem> CreateAsync(
        ActiveSession active, NewIntervalProposal request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var id = await access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageWorkOrders, token);
            var plan = await plans.Within(scope).SingleOrDefaultAsync(row => row.Id == request.PlanId, token)
                ?? throw NotFound();
            if (await context.Assets.AnyAsync(row => row.Id == plan.AssetId && row.SampleSetId != null, token))
            {
                throw WorkOrderRefusals.SampleNotAllowed();
            }

            var proposal = await ProposeAsync(plan, active, token);
            context.Add(proposal);
            events.Audit(
                "interval_proposal.created", IntervalProposal.Subject, proposal.Id, active.UserId,
                new { planId = plan.Id });
            idempotency.Complete(key, $"{collection}/{proposal.Id}");
            await context.SaveOrRejectAsync("interval_proposal.already_open", token);
            return proposal.Id;
        }, cancellationToken);
        return await ReadAsync(active, id, cancellationToken);
    }

    /// <summary>Changes the plan through its own service, with a new revision in its history.</summary>
    public async Task<IntervalProposalItem> AcceptAsync(
        ActiveSession active, Guid id, IntervalDecision decision, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        Check(decision);
        ArgumentNullException.ThrowIfNull(active);
        var seen = await ReadAsync(active, id, cancellationToken);
        if (seen.State is not IntervalProposalState.Open)
        {
            throw Decided();
        }

        await planning.ChangeIntervalAsync(
            active, seen.PlanId, seen.PlanVersion, key, $"{collection}/{id}", async token =>
            {
                // The row of the plan is held, so a second acceptance waits here and finds the first one.
                var proposal = await context.IntervalProposals.SingleAsync(row => row.Id == id, token);
                Decide(proposal, decision, IntervalProposalState.Accepted, active.UserId);
                return new(proposal.ProposedUnit, proposal.ProposedEvery, decision.Reason.Trim());
            }, cancellationToken);
        return await ReadAsync(active, id, cancellationToken);
    }

    public async Task<IntervalProposalItem> RejectAsync(
        ActiveSession active, Guid id, IntervalDecision decision, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        Check(decision);
        ArgumentNullException.ThrowIfNull(active);
        await access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var seen = plans.Within(await access.LockAsync(active, Permission.ManageWorkOrders, token));
            // The plans are only read, and without this the whole question would be, so the decision would be lost.
            var proposal = await context.IntervalProposals
                .Where(row => row.Id == id && seen.Any(plan => plan.Id == row.PlanId)).AsTracking()
                .SingleOrDefaultAsync(token)
                ?? throw NotFound();
            Decide(proposal, decision, IntervalProposalState.Rejected, active.UserId);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return proposal.Id;
        }, cancellationToken);
        return await ReadAsync(active, id, cancellationToken);
    }

    private static void Check(IntervalDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", decision.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static RejectedException Decided() => new(RejectionKind.Conflict, "interval_proposal.decided");

    private static int PerYear(double minutes, double days) => (int)Math.Round(minutes * DaysOfYear / days);

    private void Decide(
        IntervalProposal proposal, IntervalDecision decision, IntervalProposalState state, Guid userId)
    {
        if (proposal.State is not IntervalProposalState.Open)
        {
            throw Decided();
        }

        if (proposal.Version != decision.Version)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }

        proposal.State = state;
        proposal.DecisionReason = decision.Reason.Trim();
        (proposal.DecidedBy, proposal.DecidedAt) = (userId, clock.GetUtcNow());
        proposal.Version++;
        events.Audit(
            state is IntervalProposalState.Accepted ? "interval_proposal.accepted" : "interval_proposal.rejected",
            IntervalProposal.Subject, proposal.Id, userId, new { planId = proposal.PlanId });
    }

    private async Task<IntervalProposal> ProposeAsync(
        MaintenancePlan plan, ActiveSession active, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var revisions = await context.MaintenancePlanRevisions.AsNoTracking()
            .Where(row => row.PlanId == plan.Id && row.PublishedAt != null).OrderByDescending(row => row.Number)
            .ToListAsync(cancellationToken);
        if (revisions.Count == 0)
        {
            throw TooLittle();
        }

        // Only the time with the present interval says something about it.
        var current = revisions[0];
        var present = new PlanInterval(current.Unit, current.Every);
        var since = revisions.TakeWhile(row => (row.Unit, row.Every) == (current.Unit, current.Every))
            .Min(row => row.PublishedAt!.Value);
        var earliest = now.AddDays(-IntervalMethod.LongestPeriodDays);
        var from = since > earliest ? since : earliest;
        var days = (now - from).TotalDays;
        var stops = await context.Downtimes.AsNoTracking()
            .Where(row => row.AssetId == plan.AssetId && row.StartedAt >= from && row.StartedAt <= now)
            .Select(row => new { row.IsPlanned, row.StartedAt, row.EndedAt, row.WorkOrderId })
            .ToListAsync(cancellationToken);
        var failures = stops.Count(row => !row.IsPlanned);
        if (days < IntervalMethod.MinimumDays || failures < IntervalMethod.MinimumFailures)
        {
            throw TooLittle();
        }

        var proposed = IntervalMethod.Propose(present, current.WarningDays, days, failures)
            ?? throw new RejectedException(RejectionKind.Conflict, "interval_proposal.no_change");
        var works = await context.MaintenanceOccurrences.AsNoTracking()
            .Where(row => row.PlanId == plan.Id && row.WorkOrderId != null).Select(row => row.WorkOrderId!.Value)
            .ToListAsync(cancellationToken);
        var planned = PerYear(
            stops.Where(row => row.IsPlanned && row.WorkOrderId is { } work && works.Contains(work))
                .Sum(row => ((row.EndedAt ?? now) - row.StartedAt).TotalMinutes), days);
        var unplanned = PerYear(
            stops.Where(row => !row.IsPlanned).Sum(row => ((row.EndedAt ?? now) - row.StartedAt).TotalMinutes), days);
        var season = current.Months.Count == 0 ? 1 : (double)current.Months.Count / MonthsOfYear;
        var (confidence, reason) = RiskMethod.OfFailures(failures);
        return new IntervalProposal
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            PlanId = plan.Id,
            PlanVersion = plan.Version,
            Method = IntervalMethod.Name,
            MethodVersion = IntervalMethod.Version,
            Confidence = confidence,
            Reason = reason,
            PresentUnit = present.Unit,
            PresentEvery = present.Every,
            ProposedUnit = proposed.Unit,
            ProposedEvery = proposed.Every,
            FromAt = from,
            UntilAt = now,
            Failures = failures,
            PresentWorkMinutes = WorkOf(present),
            ProposedWorkMinutes = WorkOf(proposed),
            PresentDowntimeMinutes = planned + unplanned,
            ProposedDowntimeMinutes = (int)Math.Round(
                IntervalMethod.WithEachMaintenance(planned, present, proposed)
                + IntervalMethod.WithEachFailure(unplanned, present, proposed)),
            PlannedWorkIds = works,
            RepairIds = await history.Repairs(plan.AssetId).Where(row => !works.Contains(row.Id)).Select(row => row.Id)
                .ToListAsync(cancellationToken),
            CreatedBy = active.UserId,
            CreatedAt = now,
        };

        int WorkOf(PlanInterval interval) =>
            (int)Math.Round(current.EstimateMinutes * DaysOfYear * season / interval.Days);
    }

    private static RejectedException TooLittle() =>
        new(RejectionKind.Conflict, "interval_proposal.insufficient_data");

    /// <summary>
    /// The booked cost of the work of the plan and of the repairs, each currency for itself. Only lines that the person may see
    /// count, so nothing of it is stored in the proposal (ADR-0068).
    /// </summary>
    private async Task<Dictionary<Guid, ProposalCosts>> ReadCostsAsync(
        List<IntervalProposal> rows, Dictionary<Guid, Guid> assetOf, Dictionary<Guid, string> zoneOf, ActiveSession active,
        IReadOnlyCollection<AccessGrant> grants, CancellationToken cancellationToken)
    {
        if (rows.Count == 0 || AccessRules.ScopeOf(grants, Permission.ViewStockCosts) is null)
        {
            return [];
        }

        var works = rows.SelectMany(row => row.PlannedWorkIds.Concat(row.RepairIds)).Distinct().ToList();
        var visible = costs.Visible(grants, active.UserId);
        var shown = await SumAsync(visible.Shown);
        var leftOut = await SumAsync(visible.LeftOut);
        return rows.ToDictionary(row => row.Id, row => new ProposalCosts(
            CostsOf(row, Within(row, shown)), Within(row, leftOut).Any()));

        Task<List<WorkCost>> SumAsync(IQueryable<CostEntry> lines) => lines.AsNoTracking()
            .Where(line => line.WorkOrderId != null && works.Contains(line.WorkOrderId.Value))
            .GroupBy(line => new { line.WorkOrderId, line.AssetId, line.CostOn, line.Currency })
            .Select(group => new WorkCost(
                group.Key.WorkOrderId!.Value, group.Key.AssetId, group.Key.CostOn, group.Key.Currency,
                group.Sum(line => line.Amount)))
            .ToListAsync(cancellationToken);

        IEnumerable<WorkCost> Within(IntervalProposal row, List<WorkCost> lines)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneOf[assetOf[row.PlanId]]);
            var (first, last) = (zone.DayOf(row.FromAt), zone.DayOf(row.UntilAt));
            var ids = row.PlannedWorkIds.Concat(row.RepairIds).ToHashSet();
            return lines.Where(line => ids.Contains(line.WorkOrderId) && line.AssetId == assetOf[row.PlanId]
                && line.CostOn >= first && line.CostOn <= last);
        }
    }

    private static List<ProposalCost> CostsOf(IntervalProposal row, IEnumerable<WorkCost> lines)
    {
        var present = new PlanInterval(row.PresentUnit, row.PresentEvery);
        var proposed = new PlanInterval(row.ProposedUnit, row.ProposedEvery);
        var days = (row.UntilAt - row.FromAt).TotalDays;
        return [.. lines.GroupBy(line => line.Currency).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group =>
        {
            var maintenance = YearOf(group.Where(line => row.PlannedWorkIds.Contains(line.WorkOrderId)));
            var repair = YearOf(group.Where(line => !row.PlannedWorkIds.Contains(line.WorkOrderId)));
            return new ProposalCost(
                group.Key, Money(maintenance + repair),
                Money(IntervalMethod.WithEachMaintenance(maintenance, present, proposed)
                    + IntervalMethod.WithEachFailure(repair, present, proposed)));
        })];

        double YearOf(IEnumerable<WorkCost> part) => (double)part.Sum(line => line.Amount) * DaysOfYear / days;
        static decimal Money(double amount) => Math.Round((decimal)amount, DecimalsOfMoney);
    }

    private Task<T> ReadAsync<T>(
        ActiveSession active, Func<AccessScope, IReadOnlyCollection<AccessGrant>, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            return await read(scope, grants, token);
        }, cancellationToken);

    private async Task<List<IntervalProposalItem>> DescribeAsync(
        List<IntervalProposal> rows, ActiveSession active, IReadOnlyCollection<AccessGrant> grants,
        CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.PlanId).Distinct().ToList();
        var assetOf = await context.MaintenancePlans.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.AssetId, cancellationToken);
        var known = await names.ReadAssetsAsync([.. assetOf.Values.Distinct()], cancellationToken);
        var users = await names.ReadUsersAsync(
            rows.SelectMany(row => new[] { row.CreatedBy, row.DecidedBy }), cancellationToken);
        var assets = assetOf.Values.Distinct().ToList();
        var zoneOf = await context.Assets.AsNoTracking().Where(row => assets.Contains(row.Id))
            .Join(context.Facilities, row => row.FacilityId, site => site.Id, (row, site) => new { row.Id, site.TimeZone })
            .ToDictionaryAsync(row => row.Id, row => row.TimeZone, cancellationToken);
        var sums = await ReadCostsAsync(rows, assetOf, zoneOf, active, grants, cancellationToken);
        var sites = AccessRules.ScopeOf(grants, Permission.ViewStockCosts);
        return rows.ConvertAll(row =>
        {
            var asset = known[assetOf[row.PlanId]];
            var cost = sites?.Includes(asset.FacilityId) == true ? sums[row.Id] : null;
            return new IntervalProposalItem(
                row.Id, row.PlanId, row.PlanVersion, asset.Reference, asset.FacilityId, row.Method, row.MethodVersion,
                row.Confidence, row.Reason, row.FromAt, row.UntilAt, row.Failures,
                new(row.PresentUnit, row.PresentEvery, row.PresentWorkMinutes, row.PresentDowntimeMinutes),
                new(row.ProposedUnit, row.ProposedEvery, row.ProposedWorkMinutes, row.ProposedDowntimeMinutes),
                cost?.Sums, cost?.IsWithoutLabour == true, row.State, row.DecisionReason,
                row.DecidedBy is { } decider ? users.GetValueOrDefault(decider) : null, row.DecidedAt,
                users.GetValueOrDefault(row.CreatedBy), row.CreatedAt, row.Version);
        });
    }

    private sealed record WorkCost(Guid WorkOrderId, Guid? AssetId, DateOnly CostOn, string Currency, decimal Amount);

    private sealed record ProposalCosts(List<ProposalCost> Sums, bool IsWithoutLabour);
}
