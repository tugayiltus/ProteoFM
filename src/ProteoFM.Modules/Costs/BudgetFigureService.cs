using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Costs;

/// <param name="Actual">What the lines of cost say. Null for labour that was left out; a sum is without it.</param>
/// <param name="OpenCommitment">
/// Ordered and not yet an expense. Null for parts at a site with orders that the person may not see; a sum is without them.
/// </param>
/// <param name="Available">Planned less actual less open. Null when one of the two is not known in full.</param>
/// <param name="Forecast">
/// Past months at their cost, later ones at their plan, or at what is spent and ordered when this is more. Null like
/// <c>Available</c>.
/// </param>
public sealed record BudgetFigure(
    decimal Planned, decimal? Actual, decimal? OpenCommitment, decimal? Available, decimal? Forecast);

public sealed record BudgetMonthFigure(int Month, BudgetFigure Figure);

public sealed record BudgetKindFigure(CostKind Kind, BudgetFigure Figure);

public sealed record BudgetSiteFigure(Guid FacilityId, string FacilityName, BudgetFigure Figure);

public sealed record BudgetCellFigure(Guid FacilityId, CostKind Kind, int Month, BudgetFigure Figure);

/// <summary>Money in another currency than the plan. It is in none of the figures.</summary>
public sealed record BudgetOtherCurrency(string Currency, decimal Actual, decimal OpenCommitment);

/// <summary>
/// The plan of a year against what happened, at the planned sites where the person sees costs. The lines behind an actual
/// amount are the lines of cost with the same site, kind, currency and days.
/// </summary>
/// <param name="VersionNumber">
/// The approved version, or the draft while nothing is approved. Only a version with a line at a site of the person counts.
/// </param>
/// <param name="Cells">Only what is not zero everywhere.</param>
/// <param name="IsWithoutLabour">Labour was left out, because the person may not read its rate.</param>
/// <param name="IsWithoutOrders">There are orders at these sites that the person may not see.</param>
public sealed record AnnualBudgetFigures(
    Guid BudgetId, int Year, string Currency, int VersionNumber, AnnualBudgetState State, BudgetFigure Total,
    IReadOnlyList<BudgetMonthFigure> Months, IReadOnlyList<BudgetKindFigure> Kinds, IReadOnlyList<BudgetSiteFigure> Sites,
    IReadOnlyList<BudgetCellFigure> Cells, IReadOnlyList<BudgetOtherCurrency> OtherCurrencies, bool IsWithoutLabour,
    bool IsWithoutOrders);

/// <param name="IsWithoutOrders">There are orders at these sites that the person may not see.</param>
public sealed record BudgetCommitmentPage(IReadOnlyList<OpenCommitment> Items, int Total, bool IsWithoutOrders);

/// <summary>
/// The figures of an annual budget. Every amount starts at the lines that the person may read, so no sum tells about a line
/// that is hidden from them (ADR-0068, ADR-0075).
/// </summary>
public sealed class BudgetFigureService(
    ProteoDbContext context, OrganizationAccess access, AnnualBudgetService budgets, CostReader costs,
    BudgetCommitments commitments)
{
    private static readonly CostKind[] Kinds = Enum.GetValues<CostKind>();

    public Task<AnnualBudgetFigures> GetAsync(
        ActiveSession active, Guid id, Guid? facilityId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var (budget, version, plan, sites) = await FindAsync(grants, id, facilityId, token);
            var (first, last) = (new DateOnly(budget.Year, 1, 1), new DateOnly(budget.Year, BudgetMath.MonthsOfYear, 31));
            var lines = costs.Visible(grants, active.UserId);
            var spent = await lines.Shown
                .Where(row => sites.Contains(row.FacilityId) && row.CostOn >= first && row.CostOn <= last)
                .GroupBy(row => new { row.FacilityId, row.Kind, row.CostOn.Month, row.Currency })
                .Select(group => new { group.Key, Sum = group.Sum(row => row.Amount) }).ToListAsync(token);
            var leftOut = await lines.LeftOut
                .Where(row => sites.Contains(row.FacilityId) && row.CostOn >= first && row.CostOn <= last)
                .Select(row => row.FacilityId).Distinct().ToListAsync(token);

            // Whoever does not manage the costs of a site never reads its labour. They may not even see the work behind it, so
            // no line says that something is missing.
            var managed = AccessRules.ScopeOf(grants, Permission.ManageCosts);
            var withoutLabour = sites.Where(site => managed?.Includes(site) != true || leftOut.Contains(site)).ToHashSet();
            var bound = await commitments.ReadAsync(grants, active.UserId, sites, token);
            var open = bound.Lines.Where(line => line.ExpectedOn.Year == budget.Year).ToList();

            var planned = plan.ToDictionary(line => (line.FacilityId, line.Kind, line.Month), line => line.Amount);
            var actual = spent.Where(row => row.Key.Currency == budget.Currency)
                .ToDictionary(row => (row.Key.FacilityId, row.Key.Kind, row.Key.Month), row => row.Sum);
            var ordered = open.Where(line => line.Currency == budget.Currency)
                .GroupBy(line => (line.FacilityId, CostKind.Part, line.ExpectedOn.Month))
                .ToDictionary(group => group.Key, group => group.Sum(line => line.Amount));
            var today = await commitments.TodayAsync(sites, token);
            var cells = (
                from site in sites
                from kind in Kinds
                from month in Enumerable.Range(1, BudgetMath.MonthsOfYear)
                let key = (site, kind, month)
                let day = today[site].Day
                select new Cell(
                    site, kind, month, planned.GetValueOrDefault(key), actual.GetValueOrDefault(key),
                    ordered.GetValueOrDefault(key), kind != CostKind.Labour || !withoutLabour.Contains(site),
                    kind != CostKind.Part || !bound.HiddenAt.Contains(site),
                    (budget.Year, month).CompareTo((day.Year, day.Month)) < 0)).ToList();
            var names = await context.Facilities.Where(row => sites.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.Name, token);
            var others = spent.Where(row => row.Key.Currency != budget.Currency)
                .Select(row => (row.Key.Currency, Actual: row.Sum, Open: 0m))
                .Concat(open.Where(line => line.Currency != budget.Currency)
                    .Select(line => (line.Currency, Actual: 0m, Open: line.Amount)))
                .GroupBy(row => row.Currency).OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new BudgetOtherCurrency(group.Key, group.Sum(row => row.Actual), group.Sum(row => row.Open)));
            return new AnnualBudgetFigures(
                id, budget.Year, budget.Currency, version.Number, version.State, Sum(cells),
                [.. cells.GroupBy(cell => cell.Month).Select(group => new BudgetMonthFigure(group.Key, Sum([.. group])))],
                [.. cells.GroupBy(cell => cell.Kind).Select(group => new BudgetKindFigure(group.Key, Sum([.. group])))],
                [
                    .. cells.GroupBy(cell => cell.FacilityId)
                        .Select(group => new BudgetSiteFigure(group.Key, names[group.Key], Sum([.. group])))
                        .OrderBy(site => site.FacilityName, StringComparer.Ordinal).ThenBy(site => site.FacilityId),
                ],
                [
                    .. cells.Where(cell => cell is not { Planned: 0, Actual: 0, Open: 0 })
                        .Select(cell => new BudgetCellFigure(cell.FacilityId, cell.Kind, cell.Month, Sum([cell]))),
                ],
                [.. others], withoutLabour.Count > 0, bound.HiddenAt.Count > 0);
        }, cancellationToken);
    }

    /// <summary>The order lines behind the open commitment of the year, in every currency.</summary>
    public Task<BudgetCommitmentPage> ListCommitmentsAsync(
        ActiveSession active, Guid id, Guid? facilityId, int? month, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var (budget, _, _, sites) = await FindAsync(grants, id, facilityId, token);
            var bound = await commitments.ReadAsync(grants, active.UserId, sites, token);
            var rows = bound.Lines
                .Where(line => line.ExpectedOn.Year == budget.Year && (month is null || line.ExpectedOn.Month == month))
                .ToList();
            return new BudgetCommitmentPage(
                [.. rows.Skip(page.Offset).Take(page.Size)], rows.Count, bound.HiddenAt.Count > 0);
        }, cancellationToken);
    }

    private async Task<(AnnualBudget Budget, AnnualBudgetVersion Version, List<AnnualBudgetLine> Plan, Guid[] Sites)> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid id, Guid? facilityId, CancellationToken cancellationToken)
    {
        var seen = budgets.SeenLines(grants);
        var budget = await budgets.FindAsync(seen, id, cancellationToken);

        // The version is chosen before the site, so a site that the approved plan left out does not show its draft instead.
        var version = await budgets.SeenVersions(seen)
            .Where(row => row.BudgetId == id && row.State != AnnualBudgetState.Replaced)
            .OrderBy(row => row.Number).FirstOrDefaultAsync(cancellationToken) ?? throw CostRefusals.NotFound();
        var plan = await seen.AsNoTracking().Where(line => line.BudgetId == id && line.VersionNumber == version.Number
            && (facilityId == null || line.FacilityId == facilityId)).ToListAsync(cancellationToken);
        if (plan.Count == 0)
        {
            throw CostRefusals.NotFound();
        }

        return (budget, version, plan, [.. plan.Select(line => line.FacilityId).Distinct()]);
    }

    private static BudgetFigure Sum(IReadOnlyCollection<Cell> cells)
    {
        var planned = cells.Sum(cell => cell.Planned);
        var actual = cells.Where(cell => cell.HasActual).Sum(cell => cell.Actual);
        var open = cells.Where(cell => cell.HasOpen).Sum(cell => cell.Open);
        var isWhole = cells.All(cell => cell is { HasActual: true, HasOpen: true });
        return new BudgetFigure(
            planned, cells.Any(cell => cell.HasActual) ? actual : null, cells.Any(cell => cell.HasOpen) ? open : null,
            isWhole ? planned - actual - open : null,
            isWhole ? cells.Sum(cell => BudgetMath.Forecast(cell.HasPassed, cell.Planned, cell.Actual, cell.Open)) : null);
    }

    private sealed record Cell(
        Guid FacilityId, CostKind Kind, int Month, decimal Planned, decimal Actual, decimal Open, bool HasActual, bool HasOpen,
        bool HasPassed);
}
