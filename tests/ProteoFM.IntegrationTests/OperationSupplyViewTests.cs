using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>V07 and A21: what was paid for a part, what used it, and how fast equal assets use it up.</summary>
public sealed class OperationSupplyViewTests(DatabaseFixture database) : OperationTestBase(database)
{
    private const string Euro = "EUR";

    [Fact]
    public async Task VendorsOfAPartShowTheirPricesAndNoneIsHeldResponsible()
    {
        var buyer = await SignInAsync("buyer", Role.Purchaser);
        var (alpha, beta) = (await AddVendorAsync("Alpha"), await AddVendorAsync("Beta"));
        await BuyAsync(buyer.Client, alpha, 4, 5);
        await BuyAsync(buyer.Client, beta, 2, 8);
        var fault = await AddWorkAsync(new { assetId = Machine, workTypeId = await TypeOfAsync("corrective") });
        await IssueAsync(fault, 3);
        await IssueAsync(await AddWorkAsync(new { assetId = Machine, workTypeId = await TypeOfAsync("preventive") }), 1);

        var view = await Admin.OperationAsync("V07", Since(Today));

        Assert.Equal(["Alpha", "Beta"], view.Rows.Select(row => row.Text("Vendor")));
        Assert.Equal([(4m, 5m, 20m), (2m, 8m, 16m)], view.Rows.Select(row => (
            row.Value("Received")!.Value, AmountOf(row, "UnitPrice", Euro), AmountOf(row, "PaidAmount", Euro))));
        // Nobody knows from whom the four used filters came, so both rows say the same and call the relation uncertain.
        Assert.All(view.Rows, row => Assert.Equal(
            (4m, 1m, "LinkUncertain"), (row.Value("Used"), row.Value("Faults"), row.Term("SupplierLink"))));
        Assert.Equal((1m, 36m), (view.Totals.Value("Faults"), AmountOf(view.Totals, "PaidAmount", Euro)));
        Assert.Equal("NotComparable", view.Totals.Gap("Used"));

        // Reading the view changes nothing for a vendor: the next order goes through as before.
        await BuyAsync(buyer.Client, beta, 1, 8);
        Assert.Equal(3m, (await Admin.OperationAsync("V07", Since(Today))).Rows[1].Value("Received"));
    }

    [Fact]
    public async Task OrdersAndPricesEachNeedTheirOwnRight()
    {
        await BuyAsync((await SignInAsync("buyer", Role.Purchaser)).Client, await AddVendorAsync("Alpha"), 4, 5);
        var receiver = await SignInAsync("receiver", Role.Requester);
        await GiveOwnRoleAsync(
            receiver, "Receiver", "ViewReports", "ViewWorkOrders", "ViewStock", "ViewVendors", "ReceiveStock");
        var reader = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(reader, "Reader", "ViewReports", "ViewWorkOrders", "ViewStock", "ViewVendors");
        await UseAsync(Machine, 1);

        var received = Assert.Single((await receiver.Client.OperationAsync("V07", Since(Today))).Rows);
        var used = Assert.Single((await reader.Client.OperationAsync("V07", Since(Today))).Rows);

        Assert.Equal(
            ("Alpha", 4m, "NoRight", "NoRight"),
            (received.Text("Vendor"), received.Value("Received"), received.Gap("UnitPrice"), received.Gap("PaidAmount")));
        Assert.Equal(
            ("NoRight", "NoRight", "NoRight", 1m),
            (used.Gap("Vendor"), used.Gap("Received"), used.Gap("PaidAmount"), used.Value("Used")));
        Assert.Equal(["priority"], (await Admin.TryOperationAsync("V07", "&priority=High")).Fields);
    }

    [Fact]
    public async Task APartThatNoOrderBroughtHasARowForEachMonthAndNoVendor()
    {
        var first = Today;
        await UseAsync(Machine, 1);
        await GoToAsync(At(first.AddDays(40), Noon));
        await UseAsync(Machine, 2);

        var view = await Admin.OperationAsync("V07", Since(first));

        Assert.Equal([1m, 2m], view.Rows.Select(row => row.Value("Used")!.Value));
        Assert.All(view.Rows, row => Assert.Equal(
            ("NoPurchase", "NoPurchase", "NoPurchase"),
            (row.Gap("Vendor"), row.Gap("Received"), row.Gap("SupplierLink"))));
    }

    [Fact]
    public async Task AnAssetThatRunsLongerIsNotTakenForAWorseOne()
    {
        var day = Today;
        var (busy, calm, idle) = (await AddModelAsync("A"), await AddModelAsync("B"), await AddModelAsync("C"));
        await StopAsync(busy, At(day, 0), At(day, 60));
        await StopAsync(calm, At(day, 0), At(day, 60));
        await StopAsync(idle, At(day, 0), At(day, 60));
        await UseAsync(busy, 4);
        await UseAsync(calm, 2);
        await UseAsync(idle, 1);
        await UseAsync(Machine, 1);
        await GoToAsync(At(day.AddDays(1), Noon));
        await StopAsync(calm, At(day, 750), At(day, 1440));
        await StopAsync(idle, At(day, 60), At(day, 1440));

        var rows = (await Admin.OperationAsync("A21", $"&from={Text(day)}&to={Text(day)}")).Rows
            .ToDictionary(row => row.Text("AssetGroup")!);

        var (much, little) = (rows["Air Cooler A"], rows["Air Cooler B"]);
        Assert.Equal((4m, 1380m), (much.Value("Used"), much.Value("RunningMinutes")));
        Assert.Equal((2m, 690m), (little.Value("Used"), little.Value("RunningMinutes")));
        Assert.Equal(0.1739m, much.Value("UsePerHour"));
        Assert.Equal(much.Value("UsePerHour"), little.Value("UsePerHour"));

        // An asset that stood all day has hours, and they are zero. One without a record has none that anybody knows.
        Assert.Equal((0m, null, "NoHours"), RateOf(rows["Air Cooler C"]));
        Assert.Equal((null, null, "HoursUnknown"), RateOf(rows["AHU-1 Air handler"]));

        static (decimal? Minutes, decimal? Rate, string? Reason) RateOf(OperationSheetRow row) =>
            (row.Value("RunningMinutes"), row.Value("UsePerHour"), row.Gap("UsePerHour"));
    }

    [Fact]
    public async Task EqualAssetsShareTheirUsesAndTheTimeBetweenChangesIsTheirOwn()
    {
        var first = Today;
        var (one, other) = (await AddModelAsync("A", "C-1"), await AddModelAsync("A", "C-2"));
        await UseAsync(one, 1);
        await UseAsync(other, 1);
        await ReturnAsync(await UseAsync(other, 1), 1);
        await GoToAsync(Now.AddDays(10));
        await UseAsync(one, 4);

        var row = Assert.Single((await Admin.OperationAsync("A21", Since(first))).Rows);

        // Three works kept something. The filter that went back to the shelf was not used.
        Assert.Equal((2m, 3m, 6m), (row.Value("AssetCount"), row.Value("Uses"), row.Value("Used")));
        Assert.Equal((1m, 10m), (row.Value("Intervals"), row.Value("ChangeDays")));
        Assert.Equal(1000m, AmountOf(row, "CostPerUse", Lira));
        Assert.Equal("NoPurchase", row.Gap("SupplierLink"));

        var reader = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(reader, "Reader", "ViewReports", "ViewWorkOrders", "ViewStock", "ViewAssets");
        await GiveWorkAsync(reader.Member, (Guid[])(await Organization.ExecuteAsync(
            "SELECT array_agg(id) FROM org.work_orders WHERE tenant_id = $1", Organization.Id))!);
        var hidden = Assert.Single((await reader.Client.OperationAsync("A21", Since(first))).Rows);
        Assert.Equal(("NoRight", "NoRight", 6m), (hidden.Gap("CostPerUse"), hidden.Gap("Vendor"), hidden.Value("Used")));
    }

    private string Since(DateOnly day) => $"&from={Text(day)}&to={Text(Today)}";

    private static decimal AmountOf(OperationSheetRow row, string column, string currency)
    {
        var amount = Assert.Single(row.Cells[column].GetProperty("amounts").EnumerateArray().ToList());
        Assert.Equal(currency, amount.GetProperty("currency").GetString());
        return amount.GetProperty("amount").GetDecimal();
    }

    /// <summary>A work of its own that takes filters for the asset.</summary>
    private async Task<Guid> UseAsync(Guid asset, decimal quantity) =>
        await IssueAsync(await AddWorkAsync(new { assetId = asset }), quantity);

    private Task<Guid> AddModelAsync(string model, string? code = null) =>
        AddMachineAsync(code ?? $"C-{model}", new { brand = "Cooler", model });

    private async Task StopAsync(Guid asset, DateTimeOffset from, DateTimeOffset until) => await SucceedAsync(
        Admin.PostAsync($"assets/{asset}/downtimes", new
        {
            isPlanned = true,
            startedAt = from,
            endedAt = until,
            reason = "Nobody needed it.",
        }),
        HttpStatusCode.Created);

    /// <summary>An order for filters that the administrator approves and receives in full.</summary>
    private async Task BuyAsync(OrganizationClient buyer, Guid vendor, decimal quantity, decimal packPrice)
    {
        var order = (await SucceedAsync(
            buyer.PostAsync("purchase-orders", new
            {
                facilityId = Organization.FacilityId,
                warehouseId = Store,
                vendorId = vendor,
                currency = Euro,
                deliveryAddress = "Gate 2",
                invoiceAddress = "Office 1",
                lines = new[]
                {
                    new
                    {
                        partId = Filter,
                        quantity,
                        price = new { packSize = 1, packPrice, discountPercent = 0, taxPercent = 20, carriage = 0 },
                    },
                },
            }),
            HttpStatusCode.Created)).Body.GetProperty("order").GetProperty("id").GetGuid();
        foreach (var (person, step) in new[] { (buyer, "submit"), (Admin, "approve"), (buyer, "send") })
        {
            var version = await VersionOfAsync("purchase_orders", order);
            await SucceedAsync(person.PostAsync($"purchase-orders/{order}/{step}", new { version }));
        }

        var read = await Admin.ReadAsync($"purchase-orders/{order}");
        var current = read.GetProperty("versions")[0];
        await SucceedAsync(Admin.PostAsync($"purchase-orders/{order}/receive", new
        {
            orderVersion = current.GetProperty("number").GetInt32(),
            version = read.GetProperty("order").GetProperty("version").GetInt32(),
            lines = new[]
            {
                new { orderLineId = current.GetProperty("lines")[0].GetProperty("id").GetGuid(), binId = Shelf, quantity },
            },
        }));
    }
}
