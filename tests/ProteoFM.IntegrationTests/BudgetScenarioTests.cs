using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>D5 (ADR-0075): a scenario counts what a period would need, and changes nothing.</summary>
public sealed class BudgetScenarioTests(DatabaseFixture database) : AnnualBudgetTestBase(database)
{
    [Fact]
    public async Task ThreeAndFourMonthsAreComparedOverTheSameDays()
    {
        var (plan, start) = await FinishFirstWorkAsync();
        await AddCostAsync(70, new { costOn = Text(start.AddYears(-1).AddDays(10)) });
        var before = (await ReadPlanAsync(plan)).GetRawText();
        var periods = (await OccurrencesAsync(start, start.AddDays(300))).Select(row => row.GetRawText()).ToList();

        var scenario = await Admin.ReadAsync($"{YearFrom(start)}&planId={plan}&every=4");

        var comparison = scenario.GetProperty("comparison");
        Assert.Equal((3, 4, 2000m), OptionOf(comparison.GetProperty("current")));
        Assert.Equal((4, 3, 1500m), OptionOf(comparison.GetProperty("alternative")));
        Assert.Equal(-1, comparison.GetProperty("worksDifference").GetInt32());
        Assert.Equal(-500, AmountOf(comparison, "costDifference"));
        Assert.Equal((Text(start), Text(LastDay(start))), (TextOf(scenario, "from"), TextOf(scenario, "to")));

        // The estimate stays with the plan as it is: four works, and what was spent a year before.
        Assert.Equal(1, Assert.Single(RowsOf(scenario, "plans")).GetProperty("basisWorks").GetInt32());
        Assert.Equal(70, NumberOf(Assert.Single(RowsOf(scenario, "earlierUse")), "amount"));
        Assert.Equal(2070, AmountOf(scenario, "totals"));

        Assert.Equal(before, (await ReadPlanAsync(plan)).GetRawText());
        Assert.Equal(periods, (await OccurrencesAsync(start, start.AddDays(300))).Select(row => row.GetRawText()));
    }

    /// <summary>A plan without a finished work has works and no cost, and a paused one is not expected at all.</summary>
    [Fact]
    public async Task WithoutAFinishedWorkNothingIsSaidAboutTheCost()
    {
        var start = Today.AddDays(1);
        var plan = await PlanAsync(Quarterly());

        var scenario = await Admin.ReadAsync($"{YearFrom(start)}&planId={plan}&every=1&unit=Month");

        Assert.Equal(4, Assert.Single(RowsOf(scenario, "plans")).GetProperty("works").GetInt32());
        Assert.Empty(RowsOf(scenario, "totals"));
        Assert.Equal(8, scenario.GetProperty("comparison").GetProperty("worksDifference").GetInt32());
        Assert.Empty(RowsOf(scenario.GetProperty("comparison"), "costDifference"));

        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "suspend", "The hall is closed.")).Status);
        Assert.Empty(RowsOf(await Admin.ReadAsync(YearFrom(start)), "plans"));
    }

    [Fact]
    public async Task AYearWithoutPlansAndUseIsEmpty()
    {
        var scenario = await Admin.ReadAsync(YearFrom(Today.AddYears(2)));

        foreach (var name in new[] { "plans", "earlierUse", "totals" })
        {
            Assert.Empty(RowsOf(scenario, name));
        }

        Assert.Equal(JsonValueKind.Null, scenario.GetProperty("comparison").ValueKind);
    }

    [Fact]
    public async Task APersonSeesTheScenarioOfTheirSites()
    {
        var (plan, start) = await FinishFirstWorkAsync();
        await AddCostAsync(70, new { costOn = Text(start.AddYears(-1).AddDays(10)) });
        var other = await Admin.AddFacilityAsync("NORTH");
        await AddCostAsync(9, new { costOn = Text(start.AddYears(-1).AddDays(10)), facilityId = other });
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;

        var seen = await head.ReadAsync(YearFrom(start));

        Assert.Empty(RowsOf(seen, "plans"));
        Assert.Equal(9, AmountOf(seen, "totals"));
        Assert.Equal(
            HttpStatusCode.NotFound, (await head.GetAsync($"{YearFrom(start)}&planId={plan}&every=4")).Status);
        Assert.Equal(2070, AmountOf(
            await Admin.ReadAsync($"{YearFrom(start)}&facilityId={Organization.FacilityId}"), "totals"));

        // One reads costs and the other does work. A scenario needs the plans and the costs.
        var purchaser = (await SignInAsync("purchaser", Role.Purchaser)).Client;
        Assert.Equal(Forbidden, (await purchaser.GetAsync(YearFrom(start))).Refusal);
        Assert.Equal(Forbidden, (await Technician.GetAsync(YearFrom(start))).Refusal);
    }

    [Fact]
    public async Task AScenarioNeedsAPeriodAndAPlanToChange()
    {
        var plan = await PlanAsync(Quarterly());
        var path = YearFrom(Today);

        Assert.Equal(["planId"], (await Admin.GetAsync($"{path}&every=4")).Fields);
        Assert.Equal(["every"], (await Admin.GetAsync($"{path}&planId={plan}")).Fields);
        Assert.Equal(["every"], (await Admin.GetAsync($"{path}&planId={plan}&every=0")).Fields);
        Assert.Equal(["to"], (await Admin.GetAsync(PathOf(Today, Today.AddDays(-1)))).Fields);
        Assert.Equal(["to"], (await Admin.GetAsync(PathOf(Today, Today.AddDays(366)))).Fields);
    }

    private static string PathOf(DateOnly from, DateOnly to) => $"budget-scenarios?from={Text(from)}&to={Text(to)}";

    private static DateOnly LastDay(DateOnly start) => start.AddYears(1).AddDays(-1);

    private static string YearFrom(DateOnly start) => PathOf(start, LastDay(start));

    private static decimal AmountOf(JsonElement row, string name) => NumberOf(Assert.Single(RowsOf(row, name)), "amount");

    private static (int Every, int Works, decimal Cost) OptionOf(JsonElement option) =>
        (option.GetProperty("every").GetInt32(), option.GetProperty("works").GetInt32(), AmountOf(option, "costs"));

    private Terms Quarterly() => Daily() with { Unit = "Month", Every = 3 };

    /// <summary>A plan for every three months whose first work is closed and took a filter for 500.</summary>
    private async Task<(Guid Plan, DateOnly Start)> FinishFirstWorkAsync()
    {
        var start = Today.AddDays(1);
        var plan = await PlanAsync(Quarterly());
        await GoToAsync(At(start));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        await ActAsync(Technician, work, "start");
        await IssueAsync(work, 1);
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New filter." });
        await ActAsync(Planner, work, "close");
        return (plan, start);
    }
}
