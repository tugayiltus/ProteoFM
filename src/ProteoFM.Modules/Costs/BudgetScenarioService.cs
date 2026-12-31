using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Costs;

/// <param name="From">The first day of the period.</param>
/// <param name="To">The last day. At most 366 days, and at most five years from now.</param>
/// <param name="PlanId">The plan whose distance is tried. Together with <c>Every</c>.</param>
/// <param name="Every">1 to 365 units.</param>
/// <param name="Unit">Without it, the unit of the plan.</param>
public sealed record ScenarioFilter(
    DateOnly From, DateOnly To, Guid? FacilityId = null, Guid? PlanId = null, int? Every = null, RecurrenceUnit? Unit = null);

/// <summary>Amounts in different currencies are never added up.</summary>
public sealed record ScenarioAmount(string Currency, decimal Amount);

/// <param name="Works">The periods of the schedule in the period.</param>
/// <param name="BasisWorks">
/// The closed work of this plan that the average cost of one work comes from. With 0, nothing is known about the cost.
/// </param>
/// <param name="Costs">The works at the average cost.</param>
public sealed record ScenarioPlan(
    Guid PlanId, string Title, Guid FacilityId, RecurrenceUnit Unit, int Every, int Works, int BasisWorks,
    IReadOnlyList<ScenarioAmount> Costs);

/// <summary>What was spent beside planned maintenance on the same days of the year before.</summary>
public sealed record ScenarioUse(Guid FacilityId, CostKind Kind, string Currency, decimal Amount);

/// <param name="Unit">Days, weeks or months.</param>
public sealed record ScenarioOption(RecurrenceUnit Unit, int Every, int Works, IReadOnlyList<ScenarioAmount> Costs);

/// <summary>Both options are counted from the same first period of the plan, over the same days.</summary>
/// <param name="WorksDifference">The alternative less the present one.</param>
/// <param name="CostDifference">The alternative less the present one. Empty while nothing is known about the cost.</param>
public sealed record ScenarioComparison(
    Guid PlanId, ScenarioOption Current, ScenarioOption Alternative, int WorksDifference,
    IReadOnlyList<ScenarioAmount> CostDifference);

/// <param name="Plans">The approved plans that run and have a period in these days.</param>
/// <param name="Totals">The plans as they are and the earlier use. The alternative is not in it.</param>
/// <param name="IsWithoutLabour">Labour was left out, because the person may not read its rate.</param>
public sealed record BudgetScenario(
    DateOnly From, DateOnly To, IReadOnlyList<ScenarioPlan> Plans, IReadOnlyList<ScenarioUse> EarlierUse,
    IReadOnlyList<ScenarioAmount> Totals, ScenarioComparison? Comparison, bool IsWithoutLabour);

/// <summary>
/// Estimates a coming period from the maintenance plans and from what was spent a year before. It only reads: no plan, no
/// work and no budget changes by it (ADR-0075).
/// </summary>
public sealed class BudgetScenarioService(
    ProteoDbContext context, OrganizationAccess access, MaintenanceReader plans, WorkOrderReader workOrders, CostReader costs,
    TimeProvider clock)
{
    private const int LongestPeriod = 366;
    private const int YearsAhead = 5;
    private const int EarliestYear = 2000;
    private const int LongestDistance = 365;

    public Task<BudgetScenario> ReadAsync(ActiveSession active, ScenarioFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        Check(filter);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var lines = costs.Visible(grants, active.UserId);
            var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var rows = await FindPlansAsync(grants, active.UserId, scope, filter.FacilityId, token);
            if (filter.PlanId is { } wanted && !rows.Exists(row => row.PlanId == wanted))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            var ids = rows.ConvertAll(row => row.PlanId);
            var seen = workOrders.VisibleOrNone(grants, active.UserId);
            var works = await context.MaintenanceOccurrences
                .Where(row => ids.Contains(row.PlanId) && row.WorkOrderId != null && seen.Any(work =>
                    work.Id == row.WorkOrderId && work.Status == WorkOrderStatus.Closed && work.SampleSetId == null))
                .GroupBy(row => row.PlanId).Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.Key, row => row.Count, token);
            var closed = context.MaintenanceOccurrences.Where(row => ids.Contains(row.PlanId)
                && context.WorkOrders.Any(work => work.Id == row.WorkOrderId && work.Status == WorkOrderStatus.Closed));
            var spent = (await (
                    from line in lines.Shown
                    join occurrence in closed on line.WorkOrderId equals occurrence.WorkOrderId
                    group line by new { occurrence.PlanId, line.Currency } into sums
                    select new { sums.Key, Sum = sums.Sum(line => line.Amount) }).ToListAsync(token))
                .ToLookup(row => row.Key.PlanId, row => new ScenarioAmount(row.Key.Currency, row.Sum));

            var (from, to) = (filter.From.AddYears(-1), filter.To.AddYears(-1));
            var earlier = lines.Shown.Where(row => (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && row.CostOn >= from && row.CostOn <= to
                && !context.MaintenanceOccurrences.Any(one => one.WorkOrderId == row.WorkOrderId && one.WorkOrderId != null));
            var use = (await earlier.GroupBy(row => new { row.FacilityId, row.Kind, row.Currency })
                    .Select(group => new { group.Key, Sum = group.Sum(row => row.Amount) }).ToListAsync(token))
                .Where(row => row.Sum != 0)
                .Select(row => new ScenarioUse(row.Key.FacilityId, row.Key.Kind, row.Key.Currency, row.Sum))
                .OrderBy(row => row.FacilityId).ThenBy(row => row.Kind).ThenBy(row => row.Currency, StringComparer.Ordinal)
                .ToList();
            var isWithoutLabour = await lines.LeftOut.AnyAsync(
                row => (row.CostOn >= from && row.CostOn <= to
                        && (filter.FacilityId == null || row.FacilityId == filter.FacilityId))
                    || closed.Any(one => one.WorkOrderId == row.WorkOrderId), token);

            var all = rows.ConvertAll(row =>
            {
                var basis = works.GetValueOrDefault(row.PlanId);
                var count = Count(row.Revision.ToSchedule(), filter);
                return new ScenarioPlan(
                    row.PlanId, row.Revision.Title, row.FacilityId, row.Revision.Unit, row.Revision.Every, count, basis,
                    CostOf(spent[row.PlanId], basis, count));
            });
            return new BudgetScenario(
                filter.From, filter.To, [.. all.Where(plan => plan.Works > 0)], use,
                Add(all.SelectMany(plan => plan.Costs)
                    .Concat(use.Select(row => new ScenarioAmount(row.Currency, row.Amount)))),
                filter is { PlanId: { } planId, Every: { } every }
                    ? Compare(
                        rows.Find(row => row.PlanId == planId)!.Revision, all.Find(row => row.PlanId == planId)!, every, filter,
                        [.. spent[planId]])
                    : null,
                isWithoutLabour);
        }, cancellationToken);
    }

    /// <summary>The periods that the schedule has in these days, by whatever was made of them.</summary>
    internal static int Count(MaintenanceSchedule schedule, ScenarioFilter filter) =>
        schedule.After(filter.From.AddDays(-1)).TakeWhile(period => period.On <= filter.To).Count();

    private static ScenarioComparison Compare(
        MaintenancePlanRevision revision, ScenarioPlan plan, int every, ScenarioFilter filter,
        IReadOnlyList<ScenarioAmount> spent)
    {
        var unit = filter.Unit ?? revision.Unit;
        var works = Count(revision.ToSchedule() with { Unit = unit, Every = every }, filter);
        var other = CostOf(spent, plan.BasisWorks, works);
        return new ScenarioComparison(
            plan.PlanId, new ScenarioOption(plan.Unit, plan.Every, plan.Works, plan.Costs),
            new ScenarioOption(unit, every, works, other), works - plan.Works,
            Add(other.Concat(plan.Costs.Select(row => row with { Amount = -row.Amount }))));
    }

    private static List<ScenarioAmount> CostOf(IEnumerable<ScenarioAmount> spent, int basisWorks, int works) =>
        basisWorks == 0
            ? []
            : [
                .. spent.OrderBy(row => row.Currency, StringComparer.Ordinal)
                    .Select(row => row with { Amount = BudgetMath.OfWorks(row.Amount, basisWorks, works) }),
            ];

    private static List<ScenarioAmount> Add(IEnumerable<ScenarioAmount> amounts) =>
    [
        .. amounts.GroupBy(row => row.Currency).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new ScenarioAmount(group.Key, group.Sum(row => row.Amount))),
    ];

    /// <summary>
    /// The plans that the person may see in the calendar, at the sites where they also see costs. A plan without its cost
    /// would read as one that costs nothing.
    /// </summary>
    private async Task<List<PlanRow>> FindPlansAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, AccessScope scope, Guid? facilityId,
        CancellationToken cancellationToken)
    {
        var priced = AccessRules.ScopeOf(grants, Permission.ViewStockCosts);
        var everywhere = priced?.IsWholeOrganization == true;
        var sites = (priced?.FacilityIds ?? []).ToArray();
        var limits = await context.ReadLimitsAsync(userId, cancellationToken);
        var found = await (
            from plan in plans.Within(scope, facilityId)
            join revision in context.CurrentRevisions() on plan.Id equals revision.PlanId
            join asset in context.Assets on plan.AssetId equals asset.Id
            where plan.SuspendedAt == null && asset.SampleSetId == null
                && (everywhere || sites.Contains(asset.FacilityId))
            orderby revision.Title, plan.Id
            select new { plan.Id, Revision = revision, asset.FacilityId }).AsNoTracking().ToListAsync(cancellationToken);
        return
        [
            .. found.Where(row => limits is null || limits.Contains(row.Revision.WorkTypeId))
                .Select(row => new PlanRow(row.Id, row.Revision, row.FacilityId)),
        ];
    }

    private void Check(ScenarioFilter filter)
    {
        var errors = new Dictionary<string, string[]>();
        if (filter.From.Year < EarliestYear)
        {
            errors["from"] = ["invalid"];
        }

        if (filter.To < filter.From || filter.To.DayNumber - filter.From.DayNumber >= LongestPeriod
            || filter.To > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddYears(YearsAhead))
        {
            errors["to"] = ["maintenance.range"];
        }

        if (filter.PlanId is null && (filter.Every is not null || filter.Unit is not null))
        {
            errors["planId"] = ["required"];
        }

        if (filter.PlanId is not null && filter.Every is null)
        {
            errors["every"] = ["required"];
        }
        else if (filter.Every is < 1 or > LongestDistance)
        {
            errors["every"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private sealed record PlanRow(Guid PlanId, MaintenancePlanRevision Revision, Guid FacilityId);
}
