using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>S4 (ADR-0068): a department has one plan for a period and a currency, and every change of it stays readable.</summary>
public sealed class BudgetTests(DatabaseFixture database) : CostTestBase(database)
{
    [Fact]
    public async Task PlannedStandsAgainstActualInItsOwnCurrency()
    {
        var budget = await SucceedAsync(TryBudgetAsync(1000), HttpStatusCode.Created);
        await AddCostAsync(300, new { departmentId = Department });
        await AddCostAsync(40, new { departmentId = Department, currency = "EUR" });
        await AddCostAsync(5000);
        await AddCostAsync(900, new { departmentId = Department, costOn = Text(Today.AddDays(-31)) });

        var row = Assert.Single(ItemsOf(await Admin.ReadAsync(Budgets)));

        Assert.Equal(0, NumberOf(budget.Body, "actual"));
        Assert.Equal((1000m, 300m, 700m), (NumberOf(row, "amount"), NumberOf(row, "actual"), NumberOf(row, "left")));
        Assert.True(row.GetProperty("hasOtherCurrencies").GetBoolean());
    }

    [Fact]
    public async Task ANewPlanKeepsTheOneBefore()
    {
        var budget = (await SucceedAsync(TryBudgetAsync(1000), HttpStatusCode.Created)).Id;
        var change = new { amount = 1500, reason = "A second machine", version = 1 };

        var changed = await SucceedAsync(Admin.PutAsync($"{Budgets}/{budget}", change));

        Assert.Equal(1500, NumberOf(changed.Body, "amount"));
        Assert.Equal([1500m, 1000m], RowsOf(changed.Body, "versions").Select(row => NumberOf(row, "amount")));
        Assert.Equal(Outdated, (await Admin.PutAsync($"{Budgets}/{budget}", change)).Refusal);
        Assert.Equal(
            ["reason"], (await Admin.PutAsync($"{Budgets}/{budget}", new { amount = 1, reason = " ", version = 2 })).Fields);
    }

    /// <summary>Two plans for one day would both claim the same cost. Another currency or department is another plan.</summary>
    [Fact]
    public async Task PlansOfOneDepartmentDoNotOverlap()
    {
        await SucceedAsync(TryBudgetAsync(1000), HttpStatusCode.Created);

        var late = new { startsOn = Text(Today.AddDays(30)), endsOn = Text(Today.AddDays(40)) };
        Assert.Equal(Refused("budget.overlaps"), (await TryBudgetAsync(1, late)).Refusal);
        foreach (var more in new object[]
        {
            new { startsOn = Text(Today.AddDays(31)), endsOn = Text(Today.AddDays(40)) },
            new { currency = "EUR" },
            new { departmentId = await AddDepartmentAsync("LAB") },
        })
        {
            Assert.Equal(HttpStatusCode.Created, (await TryBudgetAsync(1, more)).Status);
        }

        Assert.Equal(["endsOn"], (await TryBudgetAsync(1, new { endsOn = Text(Today.AddDays(-31)) })).Fields);
    }

    private Task<Answer> TryBudgetAsync(decimal amount, object? more = null) =>
        Admin.PostAsync(Budgets, Join(
            new
            {
                facilityId = Organization.FacilityId,
                departmentId = Department,
                startsOn = Text(Today.AddDays(-30)),
                endsOn = Text(Today.AddDays(30)),
                amount,
                currency = Lira,
            },
            more));
}
