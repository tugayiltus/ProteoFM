using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>D5 (ADR-0075): planned, actual, open commitment and available, and where each of them comes from.</summary>
public sealed class BudgetFigureTests(DatabaseFixture database) : AnnualBudgetTestBase(database)
{
    /// <summary>
    /// D5-T: of 100,000 planned, 30,000 are spent and 20,000 ordered, so 50,000 are left. When 5,000 of the order become an
    /// expense, 50,000 are still left. The delivery alone changes nothing.
    /// </summary>
    [Fact]
    public async Task WhatWasOrderedAndIsUsedIsCountedOnce()
    {
        var budget = await ApproveNewAsync(LineOf(60000), LineOf(40000, "Other"));
        var work = await StartWorkAsync(Machine);
        await IssueAsync(work, 10);
        await AddCostAsync(25000);
        var order = await OrderAsync(40, 500);
        Assert.Equal((100000m, 30000m, 20000m, 50000m), await TotalAsync(budget));

        await ReceiveAsync(order, 40);
        Assert.Equal((100000m, 30000m, 20000m, 50000m), await TotalAsync(budget));

        var issue = await IssueAsync(work, 10);
        Assert.Equal((100000m, 35000m, 15000m, 50000m), await TotalAsync(budget));

        await ReturnAsync(issue, 4);
        Assert.Equal((100000m, 33000m, 17000m, 50000m), await TotalAsync(budget));
    }

    /// <summary>D5-T: the order, the use of its parts and its invoice are one expense.</summary>
    [Fact]
    public async Task TheInvoiceOfAnOrderIsNoSecondExpense()
    {
        var budget = await ApproveNewAsync(LineOf(100000));
        var order = await OrderAsync(2, 500);

        Assert.Equal(
            Refused("cost.order_already_counted"), (await TryCostAsync(1000, new { purchaseOrderId = order })).Refusal);
        Assert.Equal(["purchaseOrderId"], (await TryCostAsync(1000, new { purchaseOrderId = Guid.NewGuid() })).Fields);

        Assert.Equal((100000m, 0m, 1000m, 99000m), await TotalAsync(budget));
        var line = Assert.Single(ItemsOf(await Admin.ReadAsync($"{AnnualBudgets}/{budget}/commitments")));
        Assert.Equal(order, line.GetProperty("orderId").GetGuid());
        Assert.Equal((2m, 1000m, false), (NumberOf(line, "quantity"), NumberOf(line, "amount"),
            line.GetProperty("isReceived").GetBoolean()));
    }

    [Fact]
    public async Task ADeliveryInPartsStaysOpenAsAWhole()
    {
        var budget = await ApproveNewAsync(LineOf(10000));
        var order = await OrderAsync(3, 500);
        await ReceiveAsync(order, 1);

        var lines = ItemsOf(await Admin.ReadAsync($"{AnnualBudgets}/{budget}/commitments?month={Today.Month}"));

        Assert.Equal([(false, 1000m), (true, 500m)], lines
            .Select(row => (row.GetProperty("isReceived").GetBoolean(), NumberOf(row, "amount"))).Order());
        Assert.Equal((10000m, 0m, 1500m, 8500m), await TotalAsync(budget));

        // What does not come any more is not bound. What came still lies on the shelf.
        await StepAsync(Admin, order, "cancel", "The supplier has no more of them.");
        Assert.Equal((10000m, 0m, 500m, 9500m), await TotalAsync(budget));
    }

    /// <summary>Own labour, a vendor, material and other costs stand in the same kinds as the lines of cost.</summary>
    [Fact]
    public async Task EveryAmountLeadsToItsLines()
    {
        await AddRateAsync(100);
        var budget = await ApproveNewAsync(LineOf(1000, "Labour"), LineOf(1000, "OutsideService"), LineOf(2000));
        var work = await StartWorkAsync(Machine);
        await IssueAsync(work, 2);
        await AddTimeAsync(work);
        await AddCostAsync(300, new { kind = "OutsideService" });
        await AddCostAsync(40);
        await AddCostAsync(70, new { currency = "EUR" });

        var figures = await FiguresAsync(Admin, budget);

        foreach (var (kind, actual) in new[] { ("Labour", 200m), ("OutsideService", 300m), ("Part", 1000m), ("Other", 40m) })
        {
            Assert.Equal((kind, actual), (kind, NumberOf(KindOf(figures, kind), "actual")));
            var lines = ItemsOf(await Admin.ReadAsync(
                $"{Costs}?kind={kind}&facilityId={Organization.FacilityId}&currency={Lira}"
                + $"&from={Today.Year}-01-01&to={Today.Year}-12-31"));
            Assert.Equal((kind, actual), (kind, lines.Sum(row => NumberOf(row, "amount"))));
        }

        Assert.Equal((4000m, 1540m, 0m, 2460m), FigureOf(figures.GetProperty("total")));
        var other = Assert.Single(RowsOf(figures, "otherCurrencies"));
        Assert.Equal(("EUR", 70m), (TextOf(other, "currency"), NumberOf(other, "actual")));
        var month = Assert.Single(
            RowsOf(figures, "months"), row => row.GetProperty("month").GetInt32() == Today.Month).GetProperty("figure");
        Assert.Equal(1540, NumberOf(month, "actual"));
        Assert.True(NumberOf(month, "forecast") >= 1540);
    }

    [Fact]
    public async Task AYearWithoutCostsHasItsPlanAndNothingElse()
    {
        var budget = await DraftAsync(LineOf(1200));

        var figures = await FiguresAsync(Admin, budget);

        Assert.Equal("Draft", TextOf(figures, "state"));
        Assert.Equal((1200m, 0m, 0m, 1200m), FigureOf(figures.GetProperty("total")));
        Assert.Equal(12, RowsOf(figures, "months").Count);
        Assert.Equal((100m * (13 - Today.Month)), NumberOf(figures.GetProperty("total"), "forecast"));
        Assert.Empty(RowsOf(figures, "otherCurrencies"));
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"{AnnualBudgets}/{budget}/commitments")));
    }

    /// <summary>A purchaser reads costs without the labour, so what is left stays open instead of being too high.</summary>
    [Fact]
    public async Task NoFigureTellsAboutLabourThatIsHidden()
    {
        await AddRateAsync(100);
        var budget = await ApproveNewAsync(LineOf(1000, "Labour"), LineOf(2000));
        await AddTimeAsync(await StartWorkAsync(Machine));
        var purchaser = (await SignInAsync("purchaser", Role.Purchaser)).Client;

        var figures = await FiguresAsync(purchaser, budget);

        Assert.True(figures.GetProperty("isWithoutLabour").GetBoolean());
        Assert.Equal((1000m, -1m, 0m, -1m), FigureOf(KindOf(figures, "Labour")));
        Assert.Equal((3000m, 0m, 0m, -1m), FigureOf(figures.GetProperty("total")));
        Assert.Equal((2000m, 0m, 0m, 2000m), FigureOf(KindOf(figures, "Part")));
    }

    [Fact]
    public async Task HiddenWorkIsInNoFigure()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = (await SucceedAsync(
            Admin.PostAsync("request-categories", new { name = "Private", priority = "High" }), HttpStatusCode.Created)).Id;
        var secret = await StartWorkAsync(Machine, new { categoryId = category });
        await IssueAsync(secret, 1);
        var budget = await ApproveNewAsync(LineOf(2000));
        await SucceedAsync(MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member)));

        Assert.Equal((2000m, 0m, 0m, 2000m), await TotalAsync(budget));
        Assert.Equal(500, NumberOf((await FiguresAsync(handler.Client, budget)).GetProperty("total"), "actual"));
    }

    /// <summary>The cost and the orders of the other site are in nothing that the head of one site reads.</summary>
    [Fact]
    public async Task TheFiguresOfAnotherSiteAreMissing()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;
        var budget = await ApproveNewAsync(LineOf(5000), LineOf(200, "Other", facility: other));
        await OrderAsync(2, 500);
        await AddCostAsync(60);
        await AddCostAsync(30, new { facilityId = other });

        var figures = await FiguresAsync(head, budget);

        Assert.Equal((200m, 30m, 0m, 170m), FigureOf(figures.GetProperty("total")));
        Assert.Equal(other, Assert.Single(RowsOf(figures, "sites")).GetProperty("facilityId").GetGuid());
        Assert.False(figures.GetProperty("isWithoutOrders").GetBoolean());
        Assert.Equal((5200m, 90m, 1000m, 4110m), await TotalAsync(budget));
        Assert.Equal(
            (200m, 30m, 0m, 170m),
            FigureOf((await FiguresAsync(Admin, budget, $"?facilityId={other}")).GetProperty("total")));
    }

    /// <summary>
    /// Goods of an order that go to another site are bound there, and their use is a cost there. No transfer changes what is
    /// left of both together.
    /// </summary>
    [Fact]
    public async Task GoodsThatMoveToAnotherSiteAreBoundThere()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var side = await AddBinAsync(other);
        var budget = await ApproveNewAsync(LineOf(20000), LineOf(20000, facility: other));
        var work = await StartWorkAsync(Machine);
        await IssueAsync(work, 10);
        await ReceiveAsync(await OrderAsync(40, 500), 40);
        Assert.Equal((20000m, 0m, 0m, 20000m), await SiteAsync(budget, other));

        await TransferAsync(Shelf, side, 30);
        Assert.Equal((20000m, 5000m, 5000m, 10000m), await SiteAsync(budget, Organization.FacilityId));
        Assert.Equal((20000m, 0m, 15000m, 5000m), await SiteAsync(budget, other));
        Assert.Equal((40000m, 5000m, 20000m, 15000m), await TotalAsync(budget));
        var line = Assert.Single(ItemsOf(await Admin.ReadAsync($"{AnnualBudgets}/{budget}/commitments?facilityId={other}")));
        Assert.Equal(
            (other, 30m, 15000m, true),
            (line.GetProperty("facilityId").GetGuid(), NumberOf(line, "quantity"), NumberOf(line, "amount"),
                line.GetProperty("isReceived").GetBoolean()));

        // The technician has one running timer, so the first work rests.
        await ActAsync(Technician, work, "hold", version => new { version, reason = "Parts" });
        await Organization.GrantAsync(Member, other, Role.Technician);
        await IssueAsync(await StartWorkAsync(null, new { facilityId = other }), 10, side);
        Assert.Equal((20000m, 5000m, 10000m, 5000m), await SiteAsync(budget, other));
        Assert.Equal((40000m, 10000m, 15000m, 15000m), await TotalAsync(budget));

        await TransferAsync(side, Shelf, 20);
        Assert.Equal((20000m, 5000m, 15000m, 0m), await SiteAsync(budget, Organization.FacilityId));
        Assert.Equal((20000m, 5000m, 0m, 15000m), await SiteAsync(budget, other));
    }

    /// <summary>The goods came by an order of the first site, so whoever may not see it learns only that something is hidden.</summary>
    [Fact]
    public async Task GoodsOfAHiddenOrderOfAnotherSiteAreNotTold()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;
        var budget = await ApproveNewAsync(LineOf(20000, facility: other));
        await ReceiveAsync(await OrderAsync(40, 500), 40);
        await TransferAsync(Shelf, await AddBinAsync(other), 30);

        var figures = await FiguresAsync(head, budget);

        Assert.True(figures.GetProperty("isWithoutOrders").GetBoolean());
        Assert.Equal((20000m, 0m, -1m, -1m), FigureOf(KindOf(figures, "Part")));
        Assert.Empty(ItemsOf(await head.ReadAsync($"{AnnualBudgets}/{budget}/commitments")));
    }

    /// <summary>A store with one empty bin.</summary>
    private async Task<Guid> AddBinAsync(Guid facility)
    {
        var store = (await SucceedAsync(
            Admin.PostAsync("warehouses", new { facilityId = facility, code = "SIDE", name = "Side store" }),
            HttpStatusCode.Created)).Id;
        return (await SucceedAsync(
            Admin.PostAsync($"warehouses/{store}/bins", new { code = "B-1" }), HttpStatusCode.Created)).Id;
    }

    private Task<Answer> TransferAsync(Guid from, Guid to, decimal quantity) => SucceedAsync(
        Admin.PostAsync("stock/transfer", new { partId = Filter, fromBinId = from, toBinId = to, quantity }));

    private async Task<(decimal Planned, decimal Actual, decimal Open, decimal Available)> SiteAsync(Guid budget, Guid site) =>
        FigureOf((await FiguresAsync(Admin, budget, $"?facilityId={site}")).GetProperty("total"));

    private async Task<(decimal Planned, decimal Actual, decimal Open, decimal Available)> TotalAsync(Guid budget) =>
        FigureOf((await FiguresAsync(Admin, budget)).GetProperty("total"));
}
