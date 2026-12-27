using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class WarehouseTests(DatabaseFixture database) : StockTestBase(database)
{
    [Fact]
    public async Task AStoreHasBinsWithTheirOwnCodes()
    {
        var store = await AddWarehouseAsync("MAIN");
        var other = await AddWarehouseAsync("SIDE");
        var bin = await AddBinAsync(store, "A-01");
        await AddBinAsync(other, "A-01");

        var twice = await Admin.PostAsync($"warehouses/{store}/bins", new { code = "A-01" });
        var sameStore = await Admin.PostAsync(
            "warehouses", new { facilityId = Organization.FacilityId, code = "MAIN", name = "Again" });

        Assert.Equal((HttpStatusCode.Conflict, "warehouse.code_taken"), twice.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "warehouse.code_taken"), sameStore.Refusal);
        Assert.Equal(bin, Assert.Single(ItemsOf(await Admin.ReadAsync($"warehouses/{store}/bins"))).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task AChangeNeedsTheNewestVersion()
    {
        var store = await AddWarehouseAsync("MAIN");
        var bin = await AddBinAsync(store, "A");
        var body = new { code = "MAIN", name = "Cellar", isActive = false, version = 1 };
        var binBody = new { code = "B", isActive = true, version = 1 };

        Assert.Equal("Cellar", TextOf((await Admin.PutAsync($"warehouses/{store}", body)).Body, "name"));
        Assert.Equal(Outdated, (await Admin.PutAsync($"warehouses/{store}", body)).Refusal);
        Assert.Equal("B", TextOf((await Admin.PutAsync($"warehouses/{store}/bins/{bin}", binBody)).Body, "code"));
        Assert.Equal(Outdated, (await Admin.PutAsync($"warehouses/{store}/bins/{bin}", binBody)).Refusal);
    }

    [Fact]
    public async Task NobodyReachesTheStoreOfAnotherFacility()
    {
        var elsewhere = await Admin.AddFacilityAsync("NORTH");
        var here = await AddWarehouseAsync("HERE");
        var there = await AddWarehouseAsync("THERE", elsewhere);
        var local = await SignInAtAsync("local", Organization.FacilityId, Role.FacilityAdmin);

        var seen = ItemsOf(await local.Client.ReadAsync("warehouses"));
        var change = new { code = "X", name = "X", isActive = true, version = 1 };

        Assert.Equal(here, Assert.Single(seen).GetProperty("id").GetGuid());
        Assert.Equal(NotFound, (await local.Client.GetAsync($"warehouses/{there}/bins")).Refusal);
        Assert.Equal(NotFound, (await local.Client.PutAsync($"warehouses/{there}", change)).Refusal);
        Assert.Equal(NotFound, (await local.Client.PostAsync($"warehouses/{there}/bins", new { code = "X" })).Refusal);
        Assert.Equal(
            ["facilityId"],
            (await local.Client.PostAsync("warehouses", new { facilityId = elsewhere, code = "N", name = "N" })).Fields);
        Assert.Equal(HttpStatusCode.OK, (await local.Client.PutAsync($"warehouses/{here}", change)).Status);
    }

    [Fact]
    public async Task AStoreKeeperUsesTheStoresAndDoesNotChangeThem()
    {
        var store = await AddWarehouseAsync("MAIN");
        var keeper = await SignInAsync("keeper", Role.StoreKeeper);

        Assert.Single(ItemsOf(await keeper.Client.ReadAsync("warehouses")));
        Assert.Equal(Forbidden, (await keeper.Client.PostAsync($"warehouses/{store}/bins", new { code = "A" })).Refusal);
        Assert.Equal(
            Forbidden,
            (await keeper.Client.PostAsync(
                "warehouses", new { facilityId = Organization.FacilityId, code = "N", name = "N" })).Refusal);
    }
}
