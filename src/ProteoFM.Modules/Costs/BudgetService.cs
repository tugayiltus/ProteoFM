using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Costs;

/// <param name="EndsOn">The last day, at the site. Both days count.</param>
public sealed record NewBudget(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] Guid DepartmentId,
    [property: JsonRequired] DateOnly StartsOn, [property: JsonRequired] DateOnly EndsOn,
    [property: JsonRequired] decimal Amount, [property: JsonRequired] string Currency);

/// <param name="Reason">Why the plan changes. The amount before stays readable.</param>
public sealed record BudgetChange(
    [property: JsonRequired] decimal Amount, [property: JsonRequired] string Reason, [property: JsonRequired] int Version);

public sealed record BudgetVersionItem(int Number, decimal Amount, string? Reason, DateTimeOffset CreatedAt);

/// <param name="Actual">The cost of the department in the period and in this currency, as far as the person may see it.</param>
/// <param name="Left">
/// Planned less actual. Below zero when more was spent. Null for whoever may not see labour at the site, because the actual value
/// is then not the whole one.
/// </param>
/// <param name="IsWithoutLabour">Labour was left out of the actual value.</param>
/// <param name="HasOtherCurrencies">There is cost in the period that this budget does not contain.</param>
public sealed record BudgetItem(
    Guid Id, Guid FacilityId, Guid DepartmentId, string DepartmentName, DateOnly StartsOn, DateOnly EndsOn, string Currency,
    decimal Amount, decimal Actual, decimal? Left, bool HasOtherCurrencies, bool IsWithoutLabour, IReadOnlyList<BudgetVersionItem> Versions,
    int Version);

/// <summary>Planned money of departments against what their assets and work cost.</summary>
public sealed class BudgetService(
    ProteoDbContext context, OrganizationAccess access, CostReader costs, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private static readonly DateOnly FirstDay = new(1900, 1, 1);
    private static readonly DateOnly LastDay = new(2999, 12, 31);

    /// <param name="on">Only budgets whose period contains this day.</param>
    public Task<Page<BudgetItem>> ListAsync(
        ActiveSession active, Guid? facilityId, Guid? departmentId, DateOnly? on, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewStockCosts)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var everywhere = scope.IsWholeOrganization;
            var sites = (scope.FacilityIds ?? []).ToArray();
            var rows = context.Budgets.Where(row => (everywhere || sites.Contains(row.FacilityId))
                && (facilityId == null || row.FacilityId == facilityId)
                && (departmentId == null || row.DepartmentId == departmentId)
                && (on == null || (row.StartsOn <= on && row.EndsOn >= on)));
            return new Page<BudgetItem>(
                await ReadAsync(rows, grants, active.UserId, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<BudgetItem> CreateAsync(
        ActiveSession active, NewBudget budget, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(budget);
        var errors = new Dictionary<string, string[]>();
        errors.CheckAmount("amount", budget.Amount, PurchaseMoney.Places);
        errors.CheckCurrency("currency", budget.Currency);
        if (budget.StartsOn < FirstDay)
        {
            errors["startsOn"] = ["not_supported"];
        }

        if (budget.EndsOn < budget.StartsOn || budget.EndsOn > LastDay)
        {
            errors["endsOn"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, async (scope, token) =>
        {
            scope.Require(budget.FacilityId);
            if (!await context.Facilities.AnyAsync(row => row.Id == budget.FacilityId, token))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            if (!await context.Departments.AnyAsync(row => row.Id == budget.DepartmentId && row.IsActive, token))
            {
                throw FieldChecks.NotSupported("departmentId");
            }

            // Two plans for the same day would both claim the same cost. The organization is held, so the answer stays true.
            if (await context.Budgets.AnyAsync(
                row => row.FacilityId == budget.FacilityId && row.DepartmentId == budget.DepartmentId
                    && row.Currency == budget.Currency && row.StartsOn <= budget.EndsOn && row.EndsOn >= budget.StartsOn,
                token))
            {
                throw new RejectedException(RejectionKind.Conflict, "budget.overlaps");
            }

            var row = new Budget
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = budget.FacilityId,
                DepartmentId = budget.DepartmentId,
                StartsOn = budget.StartsOn,
                EndsOn = budget.EndsOn,
                Currency = budget.Currency,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            Plan(row, budget.Amount, null, active.UserId);
            events.Audit("budget.added", Budget.Subject, row.Id, active.UserId);
            return (row.Id, $"{collection}/{row.Id}");
        }, cancellationToken);
    }

    public Task<BudgetItem> UpdateAsync(
        ActiveSession active, Guid id, BudgetChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckAmount("amount", change.Amount, PurchaseMoney.Places);
        errors.CheckText("reason", change.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, async (scope, token) =>
        {
            var row = await context.Budgets.SingleOrDefaultAsync(known => known.Id == id, token);
            if (row is null || !scope.Includes(row.FacilityId))
            {
                throw CostRefusals.NotFound();
            }

            PurchaseRefusals.RequireVersion(row.Version, change.Version);
            row.Version++;
            Plan(row, change.Amount, change.Reason.Trim(), active.UserId);
            events.Audit("budget.changed", Budget.Subject, id, active.UserId);
            return (id, location);
        }, cancellationToken);
    }

    private void Plan(Budget budget, decimal amount, string? reason, Guid userId) => context.Add(new BudgetVersion
    {
        TenantId = budget.TenantId,
        BudgetId = budget.Id,
        Number = budget.Version,
        Amount = amount,
        Reason = reason,
        CreatedBy = userId,
        CreatedAt = clock.GetUtcNow(),
    });

    private Task<BudgetItem> WriteAsync(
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
                context.Budgets.Where(row => row.Id == id), await context.ReadGrantsAsync(active.UserId, token),
                active.UserId, 0, 1, token))[0];
        }, cancellationToken);

    private async Task<List<BudgetItem>> ReadAsync(
        IQueryable<Budget> rows, IReadOnlyCollection<Grant> grants, Guid userId, int offset, int size,
        CancellationToken cancellationToken)
    {
        var (lines, leftOut) = costs.Visible(grants, userId);
        var managed = AccessRules.ScopeOf(grants, Permission.ManageCosts);
        var found = await rows.OrderByDescending(row => row.StartsOn).ThenBy(row => row.Id).Skip(offset).Take(size)
            .Select(row => new
            {
                Budget = row,
                Department = context.Departments.Where(department => department.Id == row.DepartmentId)
                    .Select(department => department.Name).First(),
                Actual = lines.Where(line => line.FacilityId == row.FacilityId && line.DepartmentId == row.DepartmentId
                        && line.Currency == row.Currency && line.CostOn >= row.StartsOn && line.CostOn <= row.EndsOn)
                    .Sum(line => (decimal?)line.Amount) ?? 0,
                HasOthers = lines.Any(line => line.FacilityId == row.FacilityId && line.DepartmentId == row.DepartmentId
                    && line.Currency != row.Currency && line.CostOn >= row.StartsOn && line.CostOn <= row.EndsOn),
                IsWithoutLabour = leftOut.Any(line => line.FacilityId == row.FacilityId
                    && line.DepartmentId == row.DepartmentId && line.CostOn >= row.StartsOn && line.CostOn <= row.EndsOn),
            }).AsNoTracking().ToListAsync(cancellationToken);
        var ids = found.Select(row => row.Budget.Id).ToArray();
        var versions = (await context.BudgetVersions.AsNoTracking().Where(row => ids.Contains(row.BudgetId))
            .OrderByDescending(row => row.Number).ToListAsync(cancellationToken)).ToLookup(row => row.BudgetId);
        return found.ConvertAll(row =>
        {
            var plans = versions[row.Budget.Id].ToList();
            return new BudgetItem(
                row.Budget.Id, row.Budget.FacilityId, row.Budget.DepartmentId, row.Department, row.Budget.StartsOn,
                row.Budget.EndsOn, row.Budget.Currency, plans[0].Amount, row.Actual,
                managed?.Includes(row.Budget.FacilityId) == true ? plans[0].Amount - row.Actual : null, row.HasOthers,
                row.IsWithoutLabour,
                [.. plans.Select(plan => new BudgetVersionItem(plan.Number, plan.Amount, plan.Reason, plan.CreatedAt))],
                row.Budget.Version);
        });
    }
}
