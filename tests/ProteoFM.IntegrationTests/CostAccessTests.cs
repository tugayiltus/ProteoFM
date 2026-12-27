using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S4 (ADR-0068): who may see and write cost, and that no sum tells of hidden work.</summary>
public sealed class CostAccessTests(DatabaseFixture database) : CostTestBase(database)
{
    [Fact]
    public async Task ATechnicianSeesNoCost()
    {
        var work = await StartWorkAsync(Machine);
        await IssueAsync(work, 1);

        foreach (var path in new[] { Costs, $"{Costs}/summary", $"{Costs}/export?format=Csv", Budgets, Rates })
        {
            Assert.Equal(Forbidden, (await Technician.GetAsync(path)).Refusal);
        }

        Assert.Equal(Forbidden, (await TryCostAsync(1, null, Technician)).Refusal);
    }

    /// <summary>Whoever sees costs does not write them for that reason alone.</summary>
    [Fact]
    public async Task SeeingCostIsNotWritingIt()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        await AddCostAsync(20);

        Assert.Equal(20, (await SumAsync(planner)).Total);
        Assert.Equal(Forbidden, (await TryCostAsync(1, null, planner)).Refusal);
        Assert.Equal(Forbidden, (await planner.GetAsync(Rates)).Refusal);
    }

    [Fact]
    public async Task CostEndsAtTheOwnSite()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;
        await AddCostAsync(20);
        await AddCostAsync(7, new { facilityId = other });

        Assert.Equal(7, (await SumAsync(head)).Total);
        Assert.True(await HasNoCostAsync(head, $"?facilityId={Organization.FacilityId}"));
        Assert.Equal(Forbidden, (await TryCostAsync(1, null, head)).Refusal);
    }

    /// <summary>
    /// Sensitive work is missing in lines, sums, budgets and files, and no number says that something is missing. Its own team
    /// still sees it.
    /// </summary>
    [Fact]
    public async Task NoSumTellsOfHiddenWork()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = (await SucceedAsync(
            Admin.PostAsync("request-categories", new { name = "Private", priority = "High" }), HttpStatusCode.Created)).Id;
        var secret = await StartWorkAsync(Machine, new { categoryId = category });
        await IssueAsync(secret, 1);
        await AddTimeAsync(secret);
        await SucceedAsync(
            Admin.PostAsync(Budgets, new
            {
                facilityId = Organization.FacilityId,
                departmentId = Department,
                startsOn = Text(Today.AddDays(-30)),
                endsOn = Text(Today.AddDays(30)),
                amount = 1000,
                currency = Lira,
            }),
            HttpStatusCode.Created);
        await SucceedAsync(MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member)));

        var hidden = await Admin.ReadAsync($"{Costs}/summary");
        Assert.True(await HasNoCostAsync(Admin));
        Assert.True(await HasNoCostAsync(Admin, $"?workOrderId={secret}"));
        Assert.Equal(0, hidden.GetProperty("uncountedMinutes").GetInt32());
        Assert.Equal(0, NumberOf(Assert.Single(ItemsOf(await Admin.ReadAsync(Budgets))), "actual"));
        Assert.Equal(["workOrderId"], (await TryCostAsync(1, new { workOrderId = secret })).Fields);

        Assert.Equal(500, (await SumAsync(handler.Client)).Total);
        Assert.Equal(
            120, (await handler.Client.ReadAsync($"{Costs}/summary")).GetProperty("uncountedMinutes").GetInt32());
        Assert.Equal(500, NumberOf(Assert.Single(ItemsOf(await handler.Client.ReadAsync(Budgets))), "actual"));
    }
}
