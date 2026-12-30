using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>D5 (ADR-0075): the plan of a year has versions, and an approved one never changes.</summary>
public sealed class AnnualBudgetTests(DatabaseFixture database) : AnnualBudgetTestBase(database)
{
    [Fact]
    public async Task AnAmountForTheYearIsSpreadOverItsMonths()
    {
        var budget = await DraftAsync(LineOf(100), LineOf(7.50m, "Labour", 3));

        var plan = await Admin.ReadAsync($"{AnnualBudgets}/{budget}/versions/1");

        var parts = RowsOf(plan, "lines").Where(row => TextOf(row, "kind") == "Part").ToList();
        Assert.Equal(12, parts.Count);
        Assert.Equal(100, parts.Sum(row => NumberOf(row, "amount")));
        var labour = Assert.Single(RowsOf(plan, "lines"), row => TextOf(row, "kind") == "Labour");
        Assert.Equal((3, 7.50m), (labour.GetProperty("month").GetInt32(), NumberOf(labour, "amount")));
        Assert.Equal(107.50m, NumberOf(plan.GetProperty("version"), "planned"));
    }

    [Fact]
    public async Task AChangeOfAnApprovedPlanIsANewVersion()
    {
        var budget = await ApproveNewAsync(LineOf(1000, month: 1));
        var draft = new { lines = new[] { LineOf(1500, month: 1) }, reason = "A second machine", version = 2 };

        Assert.Equal(
            ["reason"],
            (await Admin.PutAsync($"{AnnualBudgets}/{budget}/draft", new { draft.lines, version = 2 })).Fields);
        var changed = (await SucceedAsync(Admin.PutAsync($"{AnnualBudgets}/{budget}/draft", draft))).Body;
        Assert.Equal(1000, NumberOf(changed, "planned"));
        Assert.Equal(["Draft", "Approved"], RowsOf(changed, "versions").Select(row => TextOf(row, "state")));
        Assert.Equal(Outdated, (await Admin.PutAsync($"{AnnualBudgets}/{budget}/draft", draft)).Refusal);

        var approved = (await SucceedAsync(
            Admin.PostAsync($"{AnnualBudgets}/{budget}/approve", new { version = 3 }))).Body;
        Assert.Equal(1500, NumberOf(approved, "planned"));
        Assert.Equal(["Approved", "Replaced"], RowsOf(approved, "versions").Select(row => TextOf(row, "state")));
        Assert.Equal([1500m, 1000m], RowsOf(approved, "versions").Select(row => NumberOf(row, "planned")));
        var before = await Admin.ReadAsync($"{AnnualBudgets}/{budget}/versions/1");
        Assert.Equal(1000, NumberOf(Assert.Single(RowsOf(before, "lines")), "amount"));
        Assert.Equal(
            Refused("annual_budget.no_draft"),
            (await Admin.PostAsync($"{AnnualBudgets}/{budget}/approve", new { version = 4 })).Refusal);
    }

    [Fact]
    public async Task ADraftIsRewrittenInPlace()
    {
        var budget = await DraftAsync(LineOf(1000), LineOf(50, "Other"));

        var changed = (await SucceedAsync(Admin.PutAsync(
            $"{AnnualBudgets}/{budget}/draft", new { lines = new[] { LineOf(20, month: 2) }, version = 1 }))).Body;

        Assert.Equal(20, NumberOf(Assert.Single(RowsOf(changed, "versions")), "planned"));
        Assert.Equal(-1, KnownOf(changed, "planned"));
    }

    /// <summary>The database itself keeps an approved version, whatever the program does.</summary>
    [Theory]
    [InlineData("UPDATE org.annual_budget_lines SET amount = 1 WHERE budget_id = $1")]
    [InlineData("DELETE FROM org.annual_budget_lines WHERE budget_id = $1")]
    [InlineData("UPDATE org.annual_budget_versions SET state = 'Draft', approved_at = NULL, approved_by = NULL WHERE budget_id = $1")]
    [InlineData("UPDATE org.annual_budget_versions SET reason = 'Other' WHERE budget_id = $1")]
    [InlineData("DELETE FROM org.annual_budget_versions WHERE budget_id = $1")]
    public async Task TheDatabaseKeepsAnApprovedVersion(string statement)
    {
        var budget = await ApproveNewAsync(LineOf(1000));

        await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(statement, budget));
    }

    /// <summary>Two plans for a site, a year and a currency would both claim the same expense.</summary>
    [Fact]
    public async Task ASiteHasOnePlanForAYearAndACurrency()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        await DraftAsync(LineOf(1000));

        Assert.Equal(
            Refused("annual_budget.overlaps"), (await TryAnnualBudgetAsync(Admin, Lira, LineOf(1, "Other"))).Refusal);
        await SucceedAsync(TryAnnualBudgetAsync(Admin, "EUR", LineOf(1)), HttpStatusCode.Created);
        await SucceedAsync(TryAnnualBudgetAsync(Admin, Lira, LineOf(1, facility: other)), HttpStatusCode.Created);
    }

    [Fact]
    public async Task APlanNeedsLinesThatSayOneThing()
    {
        Assert.Equal(["lines"], (await TryAnnualBudgetAsync(Admin, Lira)).Fields);
        Assert.Equal(["lines[0].amount"], (await TryAnnualBudgetAsync(Admin, Lira, LineOf(0.001m))).Fields);
        Assert.Equal(["lines[0].month"], (await TryAnnualBudgetAsync(Admin, Lira, LineOf(1, month: 13))).Fields);
        Assert.Equal(
            ["lines[1].month"], (await TryAnnualBudgetAsync(Admin, Lira, LineOf(1), LineOf(1, month: 5))).Fields);
        Assert.Equal(["currency"], (await TryAnnualBudgetAsync(Admin, "lira", LineOf(1))).Fields);
    }

    /// <summary>Of a plan for two sites, the head of one sees only the own lines and can change nothing.</summary>
    [Fact]
    public async Task APersonSeesThePlanOfTheirSites()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;
        var budget = await ApproveNewAsync(LineOf(1000), LineOf(200, facility: other));
        var single = await SucceedAsync(TryAnnualBudgetAsync(Admin, "EUR", LineOf(5)), HttpStatusCode.Created);

        var seen = Assert.Single(ItemsOf(await head.ReadAsync(AnnualBudgets)));

        Assert.Equal(200, NumberOf(seen, "planned"));
        Assert.Equal(200, NumberOf(Assert.Single(RowsOf(seen, "versions")), "planned"));
        Assert.Equal([other], seen.GetProperty("facilityIds").EnumerateArray().Select(row => row.GetGuid()));
        Assert.All(
            RowsOf(await head.ReadAsync($"{AnnualBudgets}/{budget}/versions/1"), "lines"),
            row => Assert.Equal(other, row.GetProperty("facilityId").GetGuid()));
        Assert.Equal(200, NumberOf((await FiguresAsync(head, budget)).GetProperty("total"), "planned"));
        var change = new { lines = new[] { LineOf(1, facility: other) }, reason = "Less", version = 2 };
        Assert.Equal(Forbidden, (await head.PutAsync($"{AnnualBudgets}/{budget}/draft", change)).Refusal);
        Assert.Equal(Forbidden, (await TryAnnualBudgetAsync(head, "USD", LineOf(1))).Refusal);
        foreach (var path in new[] { "figures", "commitments", "versions/1", $"figures?facilityId={other}" })
        {
            Assert.Equal(
                (path, HttpStatusCode.NotFound), (path, (await head.GetAsync($"{AnnualBudgets}/{single.Id}/{path}")).Status));
        }

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await head.PostAsync($"{AnnualBudgets}/{single.Id}/approve", new { version = 1 })).Status);
    }

    [Fact]
    public async Task WithoutTheRightNothingIsReadOrPlanned()
    {
        var budget = await ApproveNewAsync(LineOf(1000));
        var person = (await SignInAsync("person", Role.Technician)).Client;

        foreach (var path in new[] { AnnualBudgets, $"{AnnualBudgets}/{budget}/figures", $"{AnnualBudgets}/{budget}/commitments" })
        {
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, (await person.GetAsync(path)).Status));
        }

        Assert.Equal(Forbidden, (await TryAnnualBudgetAsync(person, "EUR", LineOf(1))).Refusal);

        // A purchaser reads costs, and does not decide about the plan.
        var purchaser = (await SignInAsync("purchaser", Role.Purchaser)).Client;
        Assert.Single(ItemsOf(await purchaser.ReadAsync(AnnualBudgets)));
        Assert.Equal(Forbidden, (await TryAnnualBudgetAsync(purchaser, "EUR", LineOf(1))).Refusal);
    }
}
