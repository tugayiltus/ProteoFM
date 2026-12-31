using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// An organization on trial buys, uses, counts, talks and reports like every other one. After the end it reads all of that, and
/// changes nothing of it until the operator lets it go on.
/// </summary>
public sealed class TrialSupplyTests(DatabaseFixture database) : AnnualBudgetTestBase(database)
{
    /// <summary>A trial has 30 days.</summary>
    private const int DaysUntilAfterTheEnd = 31;

    private static readonly (HttpStatusCode, string) Ended = (HttpStatusCode.Forbidden, "trial.ended");

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(TrialTestBase.TrialSettings) { ["Trial:AtEnd"] = "ReadOnly" };

    [Fact]
    public async Task WhatATrialBoughtAndSpentIsReadableAfterItsEndAndNothingIsAdded()
    {
        await KeepYearAsync(DaysUntilAfterTheEnd);
        await SucceedAsync(Admin.PostAsync("trials", new { }));
        var day = Today;
        var budget = await ApproveNewAsync(LineOf(10_000));
        var work = await StartWorkAsync(Machine);
        var order = await OrderAsync(2, 500);
        await ReceiveAsync(order, 1);
        await IssueAsync(work, 11);
        await AddCostAsync(100, new { workOrderId = work });
        var conversation = (await SucceedAsync(Technician.PostAsync(
            "conversations", new { personId = await Admin.MemberAsync(Organization.AdminEmail) }))).Id;
        await SucceedAsync(WriteAsync(Technician, conversation, work), HttpStatusCode.Created);
        await AssertReadableAsync();

        await GoToAsync(Api.Clock.GetUtcNow().AddDays(DaysUntilAfterTheEnd));

        Assert.False((await Admin.ReadAsync("entitlement")).GetProperty("canWrite").GetBoolean());
        await AssertReadableAsync();
        Assert.Equal(Ended, (await TryCostAsync(1, new { workOrderId = work })).Refusal);
        Assert.Equal(Ended, (await TryAnnualBudgetAsync(Admin, "EUR", LineOf(1))).Refusal);
        Assert.Equal(Ended, (await TryReceiveAsync(order, 1)).Refusal);
        Assert.Equal(Ended, (await WriteAsync(Technician, conversation, work)).Refusal);
        Assert.Equal(Ended, (await Technician.PostAsync("purchase-requests", RequestOf())).Refusal);
        await AssertReadableAsync();

        Assert.Equal(MigratorCli.Success, await TrialTestBase.ContinueAsync(Database, Organization.Slug));
        await ReceiveAsync(order, 1);
        await SucceedAsync(WriteAsync(Technician, conversation, work), HttpStatusCode.Created);

        // Eleven filters for 500 and a crane for 100. The second filter of the order has not come.
        async Task AssertReadableAsync()
        {
            Assert.Equal((0m, 5500m, 0m, 100m, 5600m), await SumAsync(Admin, $"?workOrderId={work}"));
            Assert.Equal(
                (10_000m, 5600m, 500m, 3900m), FigureOf((await FiguresAsync(Admin, budget)).GetProperty("total")));
            var period = $"&from={Text(day)}&to={Text(day)}";
            Assert.Equal(5600, (await Admin.ReportAsync("R42", period)).Value);
            var bought = Assert.Single((await Admin.OperationAsync("V07", period)).Rows);
            Assert.Equal((1m, 11m), (bought.Value("Received"), bought.Value("Used")));
            Assert.Equal(
                "PartlyReceived", TextOf((await Admin.ReadAsync($"purchase-orders/{order}")).GetProperty("order"), "state"));
            Assert.Single(ItemsOf(await Technician.ReadAsync($"conversations/{conversation}/messages")));
        }
    }

    private static Task<Answer> WriteAsync(OrganizationClient person, Guid conversation, Guid work) => person.PostAsync(
        $"conversations/{conversation}/messages", new { text = "Eleven filters are in.", workOrderId = work },
        Guid.NewGuid().ToString());

    private object RequestOf() => new { facilityId = Organization.FacilityId, partId = Filter, quantity = 1 };
}
