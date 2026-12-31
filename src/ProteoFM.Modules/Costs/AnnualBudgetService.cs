using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Costs;

/// <param name="Month">1 to 12. Without it, the amount is for the year and is spread over the twelve months.</param>
public sealed record AnnualBudgetAmount(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] CostKind Kind,
    [property: JsonRequired] decimal Amount, int? Month = null);

public sealed record NewAnnualBudget(
    [property: JsonRequired] int Year, [property: JsonRequired] string Currency,
    [property: JsonRequired] IReadOnlyList<AnnualBudgetAmount> Lines);

/// <summary>The whole draft. What is not in it is not planned any more.</summary>
/// <param name="Reason">Why the plan changes. Required from the second version on.</param>
public sealed record AnnualBudgetDraft(
    [property: JsonRequired] IReadOnlyList<AnnualBudgetAmount> Lines, [property: JsonRequired] int Version,
    string? Reason = null);

public sealed record AnnualBudgetApproval([property: JsonRequired] int Version);

public sealed record AnnualBudgetMonth(Guid FacilityId, CostKind Kind, int Month, decimal Amount);

/// <param name="Reason">
/// Why the plan changed. Null also when the version has lines at a site where the person does not see costs, because the text
/// can tell about these.
/// </param>
/// <param name="Planned">The sum of the lines at the sites of the person.</param>
public sealed record AnnualBudgetVersionItem(
    int Number, AnnualBudgetState State, string? Reason, decimal Planned, DateTimeOffset CreatedAt,
    DateTimeOffset? ApprovedAt, DateTimeOffset? ReplacedAt);

/// <param name="Planned">What the approved version plans at the sites of the person. Null while no version with a line at
/// one of them is approved.</param>
/// <param name="Versions">The latest first. Only those with a line at a site of the person.</param>
public sealed record AnnualBudgetItem(
    Guid Id, int Year, string Currency, decimal? Planned, IReadOnlyList<Guid> FacilityIds,
    IReadOnlyList<AnnualBudgetVersionItem> Versions, int Version);

/// <param name="Lines">One line for each site, kind and month with an amount.</param>
public sealed record AnnualBudgetPlan(
    Guid BudgetId, int Year, string Currency, AnnualBudgetVersionItem Version, IReadOnlyList<AnnualBudgetMonth> Lines);

/// <summary>
/// The plans of the years. A site has one plan for a year and a currency, so an expense stands against one plan only. A person
/// sees the lines of their sites and sums of these (ADR-0075).
/// </summary>
public sealed class AnnualBudgetService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const int FirstYear = 2000;
    private const int LastYear = 2999;
    private const int MostLines = 5000;

    public Task<Page<AnnualBudgetItem>> ListAsync(
        ActiveSession active, int? year, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var lines = SeenLines(grants);
            var rows = context.AnnualBudgets.Where(row => (year == null || row.Year == year)
                && lines.Any(line => line.BudgetId == row.Id && (facilityId == null || line.FacilityId == facilityId)));
            return new Page<AnnualBudgetItem>(
                await ReadAsync(rows, lines, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<AnnualBudgetPlan> GetAsync(ActiveSession active, Guid id, int number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var lines = SeenLines(grants);
            var budget = await FindAsync(lines, id, token);
            var version = await SeenVersions(lines).SingleOrDefaultAsync(
                row => row.BudgetId == id && row.Number == number, token) ?? throw CostRefusals.NotFound();
            var months = await lines.Where(row => row.BudgetId == id && row.VersionNumber == number)
                .OrderBy(row => row.FacilityId).ThenBy(row => row.Kind).ThenBy(row => row.Month)
                .Select(row => new AnnualBudgetMonth(row.FacilityId, row.Kind, row.Month, row.Amount)).ToListAsync(token);
            return new AnnualBudgetPlan(
                id, budget.Year, budget.Currency,
                Describe(version, months.Sum(row => row.Amount), await ReadPartlySeenAsync(lines, [id], token)), months);
        }, cancellationToken);
    }

    public Task<AnnualBudgetItem> CreateAsync(
        ActiveSession active, NewAnnualBudget budget, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(budget);
        var errors = new Dictionary<string, string[]>();
        errors.CheckCurrency("currency", budget.Currency);
        if (budget.Year is < FirstYear or > LastYear)
        {
            errors["year"] = ["not_supported"];
        }

        CheckLines(budget.Lines, errors);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, async (scope, token) =>
        {
            var row = new AnnualBudget
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Year = budget.Year,
                Currency = budget.Currency,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            await RequireSitesAsync(scope, row, budget.Lines, token);
            context.Add(row);
            Start(row, 1, null, budget.Lines, active.UserId);
            events.Audit("annual_budget.added", AnnualBudget.Subject, row.Id, active.UserId);
            return (row.Id, $"{collection}/{row.Id}");
        }, cancellationToken);
    }

    /// <summary>Rewrites the draft. When there is none, a new version starts and the approved one goes on.</summary>
    public Task<AnnualBudgetItem> DraftAsync(
        ActiveSession active, Guid id, AnnualBudgetDraft draft, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(draft);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("reason", draft.Reason, Lengths.Reason);
        CheckLines(draft.Lines, errors);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, async (scope, token) =>
        {
            var budget = await HoldAsync(scope, id, draft.Version, token);
            await RequireSitesAsync(scope, budget, draft.Lines, token);
            var latest = await context.AnnualBudgetVersions.Where(row => row.BudgetId == id)
                .OrderByDescending(row => row.Number).FirstAsync(token);
            var number = latest.State == AnnualBudgetState.Draft ? latest.Number : latest.Number + 1;
            var reason = string.IsNullOrWhiteSpace(draft.Reason) ? null : draft.Reason.Trim();
            if (number > 1 && reason is null)
            {
                errors["reason"] = ["required"];
                RejectedException.ThrowIfAny(errors);
            }

            if (number == latest.Number)
            {
                latest.Reason = reason;
                await context.AnnualBudgetLines.Where(row => row.BudgetId == id && row.VersionNumber == number)
                    .ExecuteDeleteAsync(token);
                Plan(budget, number, draft.Lines);
            }
            else
            {
                Start(budget, number, reason, draft.Lines, active.UserId);
            }

            events.Audit("annual_budget.changed", AnnualBudget.Subject, id, active.UserId, new { number });
            return (id, location);
        }, cancellationToken);
    }

    /// <summary>The draft holds from now on, and the version that held before is replaced.</summary>
    public Task<AnnualBudgetItem> ApproveAsync(
        ActiveSession active, Guid id, AnnualBudgetApproval approval, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(approval);
        return WriteAsync(active, key, async (scope, token) =>
        {
            await HoldAsync(scope, id, approval.Version, token);
            var draft = await context.AnnualBudgetVersions.SingleOrDefaultAsync(
                row => row.BudgetId == id && row.State == AnnualBudgetState.Draft, token)
                ?? throw new RejectedException(RejectionKind.Conflict, "annual_budget.no_draft");
            var now = clock.GetUtcNow();

            // The database allows one approved version, so the one before has to step back first.
            await context.AnnualBudgetVersions
                .Where(row => row.BudgetId == id && row.State == AnnualBudgetState.Approved)
                .ExecuteUpdateAsync(
                    row => row.SetProperty(version => version.State, AnnualBudgetState.Replaced)
                        .SetProperty(version => version.ReplacedAt, now), token);
            draft.State = AnnualBudgetState.Approved;
            draft.ApprovedBy = active.UserId;
            draft.ApprovedAt = now;
            events.Audit(
                "annual_budget.approved", AnnualBudget.Subject, id, active.UserId, new { number = draft.Number });
            return (id, location);
        }, cancellationToken);
    }

    /// <summary>The lines at the sites where the person sees costs.</summary>
    internal IQueryable<AnnualBudgetLine> SeenLines(IReadOnlyCollection<AccessGrant> grants)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ViewStockCosts)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        var everywhere = scope.IsWholeOrganization;
        var sites = (scope.FacilityIds ?? []).ToArray();
        return context.AnnualBudgetLines.Where(row => everywhere || sites.Contains(row.FacilityId));
    }

    /// <summary>The versions with one of these lines. Of any other, a person learns nothing, also not that it exists.</summary>
    internal IQueryable<AnnualBudgetVersion> SeenVersions(IQueryable<AnnualBudgetLine> lines) =>
        context.AnnualBudgetVersions.AsNoTracking().Where(
            row => lines.Any(line => line.BudgetId == row.BudgetId && line.VersionNumber == row.Number));

    internal async Task<AnnualBudget> FindAsync(
        IQueryable<AnnualBudgetLine> lines, Guid id, CancellationToken cancellationToken) =>
        await context.AnnualBudgets.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && lines.Any(line => line.BudgetId == id), cancellationToken) ?? throw CostRefusals.NotFound();

    private static void CheckLines(IReadOnlyList<AnnualBudgetAmount>? lines, Dictionary<string, string[]> errors)
    {
        if (lines is null || lines.Count is 0 or > MostLines)
        {
            errors["lines"] = [lines is null or { Count: 0 } ? "required" : "not_supported"];
            return;
        }

        var months = new HashSet<(Guid, CostKind, int)>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (line is null)
            {
                errors[$"lines[{index}]"] = ["required"];
                continue;
            }

            errors.CheckAmount($"lines[{index}].amount", line.Amount, PurchaseMoney.Places);
            if (!Enum.IsDefined(line.Kind))
            {
                errors[$"lines[{index}].kind"] = ["not_supported"];
            }

            // Two amounts for the same month could be a mistake or a sum. Nobody has to guess.
            var isTwice = line.Month is { } month
                ? !months.Add((line.FacilityId, line.Kind, month))
                : Enumerable.Range(1, BudgetMath.MonthsOfYear).Count(number => months.Add((line.FacilityId, line.Kind, number)))
                    < BudgetMath.MonthsOfYear;
            if (line.Month is < 1 or > BudgetMath.MonthsOfYear || isTwice)
            {
                errors[$"lines[{index}].month"] = ["not_supported"];
            }
        }
    }

    /// <summary>The organization is held, so no other budget takes one of these sites at the same time.</summary>
    private async Task RequireSitesAsync(
        AccessScope scope, AnnualBudget budget, IReadOnlyList<AnnualBudgetAmount> lines, CancellationToken cancellationToken)
    {
        var sites = lines.Select(line => line.FacilityId).Distinct().ToArray();
        foreach (var site in sites)
        {
            scope.Require(site);
        }

        if (await context.Facilities.CountAsync(row => sites.Contains(row.Id) && row.SampleSetId == null, cancellationToken)
            != sites.Length)
        {
            throw FieldChecks.NotSupported("facilityId");
        }

        if (await context.AnnualBudgetLines.AnyAsync(
            line => sites.Contains(line.FacilityId) && line.BudgetId != budget.Id
                && context.AnnualBudgets.Any(other => other.Id == line.BudgetId && other.Year == budget.Year
                    && other.Currency == budget.Currency)
                && context.AnnualBudgetVersions.Any(version => version.BudgetId == line.BudgetId
                    && version.Number == line.VersionNumber && version.State != AnnualBudgetState.Replaced),
            cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "annual_budget.overlaps");
        }
    }

    /// <summary>A plan of several sites is changed only by whoever manages costs at all of them.</summary>
    private async Task<AnnualBudget> HoldAsync(
        AccessScope scope, Guid id, int version, CancellationToken cancellationToken)
    {
        var budget = await context.AnnualBudgets.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw CostRefusals.NotFound();
        var sites = await context.AnnualBudgetLines
            .Where(line => line.BudgetId == id && context.AnnualBudgetVersions.Any(row => row.BudgetId == id
                && row.Number == line.VersionNumber && row.State != AnnualBudgetState.Replaced))
            .Select(line => line.FacilityId).Distinct().ToListAsync(cancellationToken);
        if (!sites.Exists(scope.Includes))
        {
            throw CostRefusals.NotFound();
        }

        sites.ForEach(scope.Require);
        PurchaseRefusals.RequireVersion(budget.Version, version);
        budget.Version++;
        return budget;
    }

    private void Start(
        AnnualBudget budget, int number, string? reason, IReadOnlyList<AnnualBudgetAmount> lines, Guid userId)
    {
        context.Add(new AnnualBudgetVersion
        {
            TenantId = budget.TenantId,
            BudgetId = budget.Id,
            Number = number,
            Reason = reason,
            CreatedBy = userId,
            CreatedAt = clock.GetUtcNow(),
        });
        Plan(budget, number, lines);
    }

    private void Plan(AnnualBudget budget, int number, IReadOnlyList<AnnualBudgetAmount> lines) =>
        context.AddRange(lines.SelectMany(line => BudgetMath.Spread(line.Month, line.Amount).Select(part => new AnnualBudgetLine
        {
            TenantId = budget.TenantId,
            BudgetId = budget.Id,
            VersionNumber = number,
            FacilityId = line.FacilityId,
            Kind = line.Kind,
            Month = part.Month,
            Amount = part.Amount,
        })));

    private Task<AnnualBudgetItem> WriteAsync(
        ActiveSession active, WriteKey? key,
        Func<AccessScope, CancellationToken, Task<(Guid Id, string Location)>> change, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageCosts, token);
            var (id, location) = await change(scope, token);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await ReadAsync(
                context.AnnualBudgets.Where(row => row.Id == id),
                SeenLines(await context.ReadGrantsAsync(active.UserId, token)), 0, 1, token))[0];
        }, cancellationToken);

    private async Task<List<AnnualBudgetItem>> ReadAsync(
        IQueryable<AnnualBudget> rows, IQueryable<AnnualBudgetLine> lines, int offset, int size,
        CancellationToken cancellationToken)
    {
        var budgets = await rows.AsNoTracking().OrderByDescending(row => row.Year).ThenBy(row => row.Currency)
            .ThenBy(row => row.Id).Skip(offset).Take(size).ToListAsync(cancellationToken);
        var ids = budgets.Select(row => row.Id).ToArray();
        var versions = (await SeenVersions(lines).Where(row => ids.Contains(row.BudgetId))
            .OrderByDescending(row => row.Number).ToListAsync(cancellationToken)).ToLookup(row => row.BudgetId);
        var sums = await lines.Where(row => ids.Contains(row.BudgetId))
            .GroupBy(row => new { row.BudgetId, row.VersionNumber, row.FacilityId })
            .Select(group => new { group.Key, Sum = group.Sum(row => row.Amount) }).ToListAsync(cancellationToken);
        var partlySeen = await ReadPartlySeenAsync(lines, ids, cancellationToken);
        return budgets.ConvertAll(budget =>
        {
            var own = sums.FindAll(row => row.Key.BudgetId == budget.Id);
            var plans = versions[budget.Id]
                .Select(row => Describe(
                    row, own.Where(sum => sum.Key.VersionNumber == row.Number).Sum(sum => sum.Sum), partlySeen))
                .ToList();
            var approved = plans.Find(plan => plan.State == AnnualBudgetState.Approved);
            var shown = approved ?? plans[0];
            return new AnnualBudgetItem(
                budget.Id, budget.Year, budget.Currency, approved?.Planned,
                [.. own.Where(sum => sum.Key.VersionNumber == shown.Number).Select(sum => sum.Key.FacilityId).Order()], plans,
                budget.Version);
        });
    }

    /// <summary>The versions with a line that is not among the ones the person sees.</summary>
    private async Task<HashSet<(Guid BudgetId, int Number)>> ReadPartlySeenAsync(
        IQueryable<AnnualBudgetLine> lines, Guid[] ids, CancellationToken cancellationToken) =>
    [
        .. (await context.AnnualBudgetLines.Where(row => ids.Contains(row.BudgetId)
                && !lines.Any(line => line.BudgetId == row.BudgetId && line.FacilityId == row.FacilityId))
            .Select(row => new { row.BudgetId, row.VersionNumber }).Distinct().ToListAsync(cancellationToken))
            .Select(row => (row.BudgetId, row.VersionNumber)),
    ];

    private static AnnualBudgetVersionItem Describe(
        AnnualBudgetVersion row, decimal planned, HashSet<(Guid BudgetId, int Number)> partlySeen) =>
        new(row.Number, row.State, partlySeen.Contains((row.BudgetId, row.Number)) ? null : row.Reason, planned,
            row.CreatedAt, row.ApprovedAt, row.ReplacedAt);
}
