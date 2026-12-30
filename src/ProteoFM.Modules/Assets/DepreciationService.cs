using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Assets;

/// <param name="RenewsOn">The day of a planned renewal.</param>
/// <param name="RenewalPrice">The price of the new asset, in the same currency.</param>
public sealed record DepreciationQuestion(
    DepreciationPlan Plan, string Currency, DateOnly? RenewsOn, decimal? RenewalPrice);

/// <param name="NetValue">What the old asset is still worth on that day.</param>
/// <param name="MonthlyCostUntilThen">The loss of value up to that day for each full month. Null before the first one ends.</param>
/// <param name="MonthlyCostAfter">
/// The same for the new asset, with equal amounts, the same time of use and the same share of residual value.
/// </param>
public sealed record RenewalScenario(
    DateOnly RenewsOn, decimal Price, decimal NetValue, decimal? MonthlyCostUntilThen, decimal MonthlyCostAfter);

/// <summary>
/// A scenario for planning with the numbers of the question. Nothing is stored, no accounting entry comes from it, and it
/// changes neither the asset nor any line of cost.
/// </summary>
/// <param name="NetValue">The value today, at the site of the asset.</param>
public sealed record DepreciationScenario(
    Guid AssetId, string Currency, DateOnly Today, decimal NetValue, IReadOnlyList<DepreciationStep> Steps,
    RenewalScenario? Renewal);

/// <summary>Answers what an asset is worth over time. Needs the right to see costs at its site.</summary>
public sealed class DepreciationService(ProteoDbContext context, OrganizationAccess access, TimeProvider clock)
{
    private static readonly DateOnly FirstDay = new(1900, 1, 1);
    private static readonly DateOnly LastDay = new(2999, 12, 31);

    public Task<DepreciationScenario> CalculateAsync(
        ActiveSession active, Guid assetId, DepreciationQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(question);
        Validate(question);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var assets = AccessRules.ScopeOf(grants, Permission.ViewAssets);
            var costs = AccessRules.ScopeOf(grants, Permission.ViewStockCosts);
            if (assets is null || costs is null)
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var site = await context.Assets.Where(row => row.Id == assetId)
                .Join(context.Facilities, row => row.FacilityId, row => row.Id, (_, row) => new { row.Id, row.TimeZone })
                .SingleOrDefaultAsync(token);
            if (site is null || !assets.Includes(site.Id) || !costs.Includes(site.Id))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            var plan = question.Plan;
            var today = TimeZoneInfo.FindSystemTimeZoneById(site.TimeZone).DayOf(clock.GetUtcNow());
            return new DepreciationScenario(
                assetId, question.Currency, today, Depreciation.ValueOn(plan, today), Depreciation.Schedule(plan),
                question is { RenewsOn: { } day, RenewalPrice: { } price } ? Renew(plan, day, price) : null);
        }, cancellationToken);
    }

    private static RenewalScenario Renew(DepreciationPlan plan, DateOnly day, decimal price)
    {
        var months = Depreciation.MonthsUntil(plan, day);
        var value = Depreciation.ValueOn(plan, day);
        return new RenewalScenario(
            day, price, value, months == 0 ? null : PurchaseMoney.Round((plan.Cost - value) / months),
            PurchaseMoney.Round((price - (price * plan.Residual / plan.Cost)) / plan.Months));
    }

    private static void Validate(DepreciationQuestion question)
    {
        var plan = question.Plan;
        var errors = new Dictionary<string, string[]>();
        errors.CheckAmount("cost", plan.Cost, PurchaseMoney.Places);
        errors.CheckCurrency("currency", question.Currency);
        Require("residual", plan.Residual >= 0 && plan.Residual < plan.Cost
            && decimal.Round(plan.Residual, PurchaseMoney.Places) == plan.Residual);
        Require("months", plan.Months is > 0 and <= Depreciation.LongestMonths);
        Require("startsOn", plan.StartsOn >= FirstDay && plan.StartsOn <= LastDay);
        Require("factor", plan.Factor is >= 1 and <= Depreciation.LargestFactor);
        Require("renewsOn", question.RenewsOn is not { } day || (day >= plan.StartsOn && day <= LastDay));
        Require("renewalPrice", (question.RenewalPrice is null) == (question.RenewsOn is null)
            && question.RenewalPrice is not (<= 0 or > StockRules.LargestQuantity));
        RejectedException.ThrowIfAny(errors);

        void Require(string field, bool isRight)
        {
            if (!isRight)
            {
                errors[field] = ["not_supported"];
            }
        }
    }
}
