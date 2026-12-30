using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>D5 (ADR-0075): where a part is, who delivers it, and how to get what is missing.</summary>
public sealed class PartSupplyTests(DatabaseFixture database) : AnnualBudgetTestBase(database)
{
    [Fact]
    public async Task ATransferIsOfferedBeforeAPurchase()
    {
        var side = await AddStoreAsync("SIDE", Organization.FacilityId, 4);
        var far = await AddStoreAsync("FAR", await Admin.AddFacilityAsync("NORTH"), 20);

        var need = (await SupplyAsync(Admin, $"?warehouseId={Store}&quantity=40")).GetProperty("need");

        Assert.Equal((10m, 30m), (NumberOf(need, "available"), NumberOf(need, "missing")));
        Assert.Equal(
            [("Transfer", side, 4m, true), ("Transfer", far, 20m, true), ("Purchase", null, 6m, true)], OptionsOf(need));

        // The offer changed nothing: no part moved and nobody was asked to buy.
        var stores = RowsOf(await SupplyAsync(Admin), "stores");
        Assert.Equal(
            [("FAR", 20m), ("Main store", 10m), ("SIDE", 4m)],
            stores.Select(row => (TextOf(row, "name"), NumberOf(row, "onHand"))));
        Assert.Empty(RowsOf(await Admin.ReadAsync("purchase-requests"), "items"));
        Assert.Empty(RowsOf(await Admin.ReadAsync("purchase-orders"), "items"));
    }

    [Fact]
    public async Task WhatAnotherStoreHasIsNotBought()
    {
        var side = await AddStoreAsync("SIDE", Organization.FacilityId, 4);

        var missing = (await SupplyAsync(Admin, $"?warehouseId={Store}&quantity=12")).GetProperty("need");
        Assert.Equal([("Transfer", side, 2m, true)], OptionsOf(missing));

        var enough = (await SupplyAsync(Admin, $"?warehouseId={Store}&quantity=10")).GetProperty("need");
        Assert.Equal(0, NumberOf(enough, "missing"));
        Assert.Empty(OptionsOf(enough));
    }

    [Fact]
    public async Task WhatIsReservedIsNotOffered()
    {
        var work = await StartWorkAsync(Machine);
        await SucceedAsync(
            Admin.PostAsync("stock/reserve", new { workOrderId = work, partId = Filter, binId = Shelf, quantity = 7 }),
            HttpStatusCode.Created);
        var side = await AddStoreAsync("SIDE", Organization.FacilityId, 1);

        var supply = await SupplyAsync(Admin, $"?warehouseId={side}&quantity=5");

        var store = Assert.Single(RowsOf(supply, "stores"), row => TextOf(row, "name") == "Main store");
        Assert.Equal(
            (10m, 7m, 3m), (NumberOf(store, "onHand"), NumberOf(store, "reserved"), NumberOf(store, "available")));
        Assert.Equal(
            [("Transfer", Store, 3m, true), ("Purchase", null, 1m, true)], OptionsOf(supply.GetProperty("need")));
    }

    [Fact]
    public async Task APersonSeesTheStoresOfTheirSites()
    {
        var north = await Admin.AddFacilityAsync("NORTH");
        var far = await AddStoreAsync("FAR", north, 20);
        var keeper = (await SignInAsync("keeper", Role.StoreKeeper)).Client;

        var supply = await SupplyAsync(keeper, $"?warehouseId={Store}&quantity=12");
        Assert.Equal(["Main store"], RowsOf(supply, "stores").Select(row => TextOf(row, "name")));
        Assert.All(RowsOf(supply, "movements"), row => Assert.Equal(Store, row.GetProperty("warehouseId").GetGuid()));
        Assert.Equal([("Purchase", null, 2m, true)], OptionsOf(supply.GetProperty("need")));

        // The store of the other site is refused like one that does not exist.
        foreach (var hidden in new[] { far, Guid.NewGuid() })
        {
            Assert.Equal(["warehouseId"], (await keeper.GetAsync(PathOf($"?warehouseId={hidden}&quantity=1"))).Fields);
        }

        // A technician of both sites reads both stores and may move nothing.
        await Organization.GrantAsync(Member, north, Role.Technician);
        var read = (await SupplyAsync(Technician, $"?warehouseId={Store}&quantity=12")).GetProperty("need");
        Assert.Equal([("Transfer", far, 2m, false)], OptionsOf(read));
    }

    [Fact]
    public async Task TheLastPurchaseAndTheVendorsAreShown()
    {
        await AddVendorAsync("Beta", new { kind = "Supplier", externalCode = "V-2", partIds = new[] { Filter } });
        var order = await OrderAsync(5, 400);
        Assert.Equal(JsonValueKind.Null, (await SupplyAsync(Admin)).GetProperty("lastPurchase").ValueKind);
        await ReceiveAsync(order, 3);

        var supply = await SupplyAsync(Admin);

        Assert.Equal(["Beta"], RowsOf(supply, "vendors").Select(row => TextOf(row, "name")));
        var last = supply.GetProperty("lastPurchase");
        Assert.Equal(order, last.GetProperty("orderId").GetGuid());
        Assert.Equal(
            ("Alpha", 3m, 400m, Lira),
            (TextOf(last.GetProperty("vendor"), "name"), NumberOf(last, "quantity"), NumberOf(last, "unitPrice"),
                TextOf(last, "currency")));
        Assert.Equal("Receipt", TextOf(RowsOf(supply, "movements")[0], "kind"));

        // A technician sees the stock. Vendors, orders and prices need other rights.
        var plain = await SupplyAsync(Technician);
        Assert.False(plain.GetProperty("seesPurchases").GetBoolean());
        Assert.Equal(JsonValueKind.Null, plain.GetProperty("vendors").ValueKind);
        Assert.Equal(JsonValueKind.Null, plain.GetProperty("lastPurchase").ValueKind);
        Assert.All(
            RowsOf(plain, "movements"), row => Assert.Equal(JsonValueKind.Null, row.GetProperty("unitCost").ValueKind));
    }

    [Fact]
    public async Task AReceiptThatWasTakenBackIsNoPurchase()
    {
        var order = await OrderAsync(5, 400);
        await ReceiveAsync(order, 3);
        var read = await Admin.ReadAsync($"purchase-orders/{order}");
        var receipt = Assert.Single(RowsOf(read, "receipts")).GetProperty("id").GetGuid();
        await SucceedAsync(Admin.PostAsync($"purchase-receipts/{receipt}/reverse", new
        {
            version = read.GetProperty("order").GetProperty("version").GetInt32(),
            reason = "Wrong order.",
        }));

        var supply = await SupplyAsync(Admin);

        Assert.True(supply.GetProperty("seesPurchases").GetBoolean());
        Assert.Equal(JsonValueKind.Null, supply.GetProperty("lastPurchase").ValueKind);
    }

    [Fact]
    public async Task AQuestionNamesTheStoreAndTheQuantity()
    {
        Assert.Equal(["quantity"], (await Admin.GetAsync(PathOf($"?warehouseId={Store}"))).Fields);
        Assert.Equal(["warehouseId"], (await Admin.GetAsync(PathOf("?quantity=1"))).Fields);
        foreach (var quantity in new[] { "0", "0.5", "-1" })
        {
            Assert.Equal(["quantity"], (await Admin.GetAsync(PathOf($"?warehouseId={Store}&quantity={quantity}"))).Fields);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"parts/{Guid.NewGuid()}/supply")).Status);
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        Assert.Equal(Forbidden, (await requester.GetAsync(PathOf(""))).Refusal);
    }

    private static IEnumerable<(string? Way, Guid? Store, decimal Quantity, bool IsAllowed)> OptionsOf(JsonElement need) =>
        RowsOf(need, "options").Select(row => (
            TextOf(row, "way"),
            row.GetProperty("warehouseId").ValueKind == JsonValueKind.Null ? (Guid?)null : row.GetProperty("warehouseId").GetGuid(),
            NumberOf(row, "quantity"), row.GetProperty("isAllowed").GetBoolean()));

    private string PathOf(string query) => $"parts/{Filter}/supply{query}";

    private Task<JsonElement> SupplyAsync(OrganizationClient person, string query = "") => person.ReadAsync(PathOf(query));

    /// <summary>A store with one bin and some filters.</summary>
    private async Task<Guid> AddStoreAsync(string name, Guid facility, decimal quantity)
    {
        var store = (await SucceedAsync(
            Admin.PostAsync("warehouses", new { facilityId = facility, code = name, name }), HttpStatusCode.Created)).Id;
        var bin = (await SucceedAsync(
            Admin.PostAsync($"warehouses/{store}/bins", new { code = "B-1" }), HttpStatusCode.Created)).Id;
        await SucceedAsync(Admin.PostAsync("stock/receive", new { partId = Filter, binId = bin, quantity }));
        return store;
    }
}
