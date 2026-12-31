using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>D5 (ADR-0075): one system keeps the quantities of a store or a part, and everybody else is refused.</summary>
public sealed class StockSourceTests(DatabaseFixture database) : AnnualBudgetTestBase(database)
{
    private const string Sources = "stock-sources";
    private const string Ledger = "Ledger of the group";

    /// <summary>The database keeps microseconds.</summary>
    private static readonly TimeSpan Precision = TimeSpan.FromMilliseconds(1);

    private static readonly (HttpStatusCode, string) Elsewhere = Refused("stock.source_is_elsewhere");

    [Fact]
    public async Task OnlyTheNamedSystemChangesTheQuantities()
    {
        var work = await StartWorkAsync(Machine);
        var issue = await IssueAsync(work, 2);
        var order = await OrderAsync(5, 100);
        var (_, side) = await AddStoreAsync("SIDE", Organization.FacilityId);
        await SucceedAsync(Admin.PostAsync("stock/receive", new { partId = Filter, binId = side, quantity = 4 }));
        await AddSourceAsync(new { warehouseId = Store });

        // Work still reserves what the list says that the store has.
        var held = await SucceedAsync(
            Admin.PostAsync("stock/reserve", new { workOrderId = work, partId = Filter, binId = Shelf, quantity = 3 }),
            HttpStatusCode.Created);

        Answer[] refused =
        [
            await Admin.PostAsync("stock/receive", new { partId = Filter, binId = Shelf, quantity = 1 }),
            await Admin.PostAsync(
                "stock/transfer", new { partId = Filter, fromBinId = Shelf, toBinId = side, quantity = 1 }),
            await Admin.PostAsync(
                "stock/transfer", new { partId = Filter, fromBinId = side, toBinId = Shelf, quantity = 1 }),
            await Admin.PostAsync("stock/count", new { partId = Filter, binId = Shelf, counted = 8 }),
            await Admin.PostAsync("stock/count", new { partId = Filter, binId = Shelf, counted = 9, reason = "Found one." }),
            await Admin.PostAsync("stock/issue", new { reservationId = held.Id, quantity = 1 }),
            await Admin.PostAsync("stock/return", new { issueId = issue, binId = Shelf, quantity = 1 }),
            await TryReceiveAsync(order, 5),
        ];

        Assert.All(refused, answer => Assert.Equal(Elsewhere, answer.Refusal));
        Assert.Equal([("Main store", 8m, 3m), ("SIDE", 4m, 0m)], await StoresAsync());

        // The other store is still ours.
        await SucceedAsync(Admin.PostAsync("stock/receive", new { partId = Filter, binId = side, quantity = 1 }));
    }

    [Fact]
    public async Task AListSetsTheBinsAndTheTimeOfTheReconciliation()
    {
        var source = await AddSourceAsync(new { warehouseId = Store });
        Assert.Equal(JsonValueKind.Null, source.Body.GetProperty("lastReconciledAt").ValueKind);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));

        var first = await SucceedAsync(ReconcileAsync(source.Id, 1, 7));

        Assert.Equal(1, first.Body.GetProperty("changed").GetInt32());
        Assert.Equal([("Main store", 7m, 0m)], await StoresAsync());
        var supply = await Admin.ReadAsync($"parts/{Filter}/supply");
        var store = RowsOf(supply, "stores")[0];
        Assert.Equal(Ledger, TextOf(store, "source"));
        Assert.Equal(Api.Clock.GetUtcNow(), TimeOf(store), Precision);
        var movement = RowsOf(supply, "movements")[0];
        Assert.Equal(
            ("Count", -3m, Ledger), (TextOf(movement, "kind"), NumberOf(movement, "quantity"), TextOf(movement, "reason")));

        // A list without a difference writes no line. The time still says that somebody compared.
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = await SucceedAsync(ReconcileAsync(source.Id, 2, 7));
        Assert.Equal(0, second.Body.GetProperty("changed").GetInt32());
        Assert.Equal(Api.Clock.GetUtcNow(), TimeOf(second.Body.GetProperty("source")), Precision);
        Assert.Equal(Outdated, (await ReconcileAsync(source.Id, 2, 6)).Refusal);
    }

    [Fact]
    public async Task AListOfAnotherSystemIsRefused()
    {
        var source = await AddSourceAsync(new { warehouseId = Store });

        Assert.Equal(Elsewhere, (await ReconcileAsync(source.Id, 1, 7, name: "Another ledger")).Refusal);

        Assert.Equal([("Main store", 10m, 0m)], await StoresAsync());
        var read = Assert.Single(RowsOf(await Admin.ReadAsync(Sources), "items"));
        Assert.Equal(JsonValueKind.Null, read.GetProperty("lastReconciledAt").ValueKind);
    }

    [Fact]
    public async Task AListNeverTakesWhatIsReserved()
    {
        var work = await StartWorkAsync(Machine);
        await SucceedAsync(
            Admin.PostAsync("stock/reserve", new { workOrderId = work, partId = Filter, binId = Shelf, quantity = 6 }),
            HttpStatusCode.Created);
        var source = await AddSourceAsync(new { warehouseId = Store });

        Assert.Equal(Refused("stock.below_reserved"), (await ReconcileAsync(source.Id, 1, 5)).Refusal);
        await SucceedAsync(ReconcileAsync(source.Id, 1, 6));

        Assert.Equal([("Main store", 6m, 6m)], await StoresAsync());
    }

    [Fact]
    public async Task TheSourceOfAPartGoesBeforeTheOneOfAStore()
    {
        var ofStore = await AddSourceAsync(new { warehouseId = Store });
        var ofPart = await AddSourceAsync(new { partId = Filter }, "Parts register");

        Assert.Equal(Elsewhere, (await ReconcileAsync(ofStore.Id, 1, 7)).Refusal);
        await SucceedAsync(ReconcileAsync(ofPart.Id, 1, 4, name: "Parts register"));

        var store = RowsOf(await Admin.ReadAsync($"parts/{Filter}/supply"), "stores")[0];
        Assert.Equal((4m, "Parts register"), (NumberOf(store, "onHand"), TextOf(store, "source")));
    }

    [Fact]
    public async Task ATransferFromAnotherSystemIsNotAllowed()
    {
        var (side, _) = await AddStoreAsync("SIDE", Organization.FacilityId);
        var path = $"parts/{Filter}/supply?warehouseId={side}&quantity=2";
        Assert.True(await IsAllowedAsync());

        await AddSourceAsync(new { warehouseId = Store });

        // The offer stays, because the parts are there. The transfer itself is a matter of the other system.
        Assert.False(await IsAllowedAsync());

        async Task<bool> IsAllowedAsync()
        {
            var option = Assert.Single(RowsOf((await Admin.ReadAsync(path)).GetProperty("need"), "options"));
            Assert.Equal("Transfer", TextOf(option, "way"));
            return option.GetProperty("isAllowed").GetBoolean();
        }
    }

    [Fact]
    public async Task APersonDecidesForTheStoresOfTheirSites()
    {
        var north = await Admin.AddFacilityAsync("NORTH");
        var (far, farBin) = await AddStoreAsync("FAR", north);
        var here = await AddSourceAsync(new { warehouseId = Store });
        var manager = (await SignInAtAsync("manager", north, Role.FacilityAdmin)).Client;
        var keeper = (await SignInAtAsync("keeper", north, Role.StoreKeeper)).Client;

        Assert.Equal(["warehouseId"], (await TrySourceAsync(manager, new { warehouseId = Store })).Fields);
        Assert.Equal(["partId"], (await TrySourceAsync(manager, new { partId = Filter })).Fields);
        Assert.Equal(Forbidden, (await TrySourceAsync(keeper, new { warehouseId = far })).Refusal);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.DeleteAsync($"{Sources}/{here.Id}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await ReconcileAsync(here.Id, 1, 7, person: keeper)).Status);
        Assert.Empty(RowsOf(await manager.ReadAsync(Sources), "items"));

        var there = await SucceedAsync(TrySourceAsync(manager, new { warehouseId = far }), HttpStatusCode.Created);
        Assert.Equal(there.Id, Assert.Single(RowsOf(await keeper.ReadAsync(Sources), "items")).GetProperty("id").GetGuid());
        await SucceedAsync(ReconcileAsync(there.Id, 1, 3, farBin, person: keeper));

        // The source of a part holds for all sites, but a keeper brings only the numbers of their own ones.
        var ofPart = await AddSourceAsync(new { partId = Filter });
        Assert.Equal(["bins[0].binId"], (await ReconcileAsync(ofPart.Id, 1, 7, person: keeper)).Fields);
        await SucceedAsync(ReconcileAsync(ofPart.Id, 1, 2, farBin, person: keeper));
        Assert.Equal([("FAR", 2m, 0m), ("Main store", 10m, 0m)], await StoresAsync());
    }

    [Fact]
    public async Task AStoreHasOneSourceUntilItIsTakenAway()
    {
        var source = await AddSourceAsync(new { warehouseId = Store });
        Assert.Equal(
            Refused("stock.source_exists"), (await TrySourceAsync(Admin, new { warehouseId = Store }, "Second")).Refusal);

        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Sources}/{source.Id}")).Status);

        await SucceedAsync(Admin.PostAsync("stock/receive", new { partId = Filter, binId = Shelf, quantity = 1 }));
        Assert.Equal([("Main store", 11m, 0m)], await StoresAsync());
    }

    [Fact]
    public async Task ASourceAndAListAreComplete()
    {
        Assert.Equal(["warehouseId"], (await TrySourceAsync(Admin, new { })).Fields);
        Assert.Equal(["warehouseId"], (await TrySourceAsync(Admin, new { warehouseId = Store, partId = Filter })).Fields);
        Assert.Equal(["name"], (await TrySourceAsync(Admin, new { warehouseId = Store }, " ")).Fields);

        var source = await AddSourceAsync(new { warehouseId = Store });
        var (_, side) = await AddStoreAsync("SIDE", Organization.FacilityId);
        var line = new { partId = Filter, binId = Shelf, quantity = 7m };
        Assert.Equal(["bins"], (await TryListAsync(source.Id)).Fields);
        Assert.Equal(["bins"], (await TryListAsync(source.Id, line, line)).Fields);
        Assert.Equal(
            ["bins[1].partId"],
            (await TryListAsync(source.Id, line, new { partId = Guid.NewGuid(), binId = Shelf, quantity = 1m })).Fields);
        Assert.Equal(["bins[0].quantity"], (await ReconcileAsync(source.Id, 1, 0.5m)).Fields);
        Assert.Equal(["bins[0].quantity"], (await ReconcileAsync(source.Id, 1, -1)).Fields);
        Assert.Equal(["bins[0].binId"], (await ReconcileAsync(source.Id, 1, 1, side)).Fields);

        // A list is taken over as a whole or not at all.
        Assert.Equal([("Main store", 10m, 0m)], await StoresAsync());
    }

    private static DateTimeOffset TimeOf(JsonElement row) => row.GetProperty("lastReconciledAt").GetDateTimeOffset();

    private static Task<Answer> TrySourceAsync(OrganizationClient person, object owner, string name = Ledger) =>
        person.PostAsync(Sources, Join(new { name }, owner));

    private Task<Answer> AddSourceAsync(object owner, string name = Ledger) =>
        SucceedAsync(TrySourceAsync(Admin, owner, name), HttpStatusCode.Created);

    private Task<Answer> TryListAsync(Guid source, params object[] bins) =>
        Admin.PostAsync($"{Sources}/{source}/reconciliations", new { source = Ledger, bins, version = 1 });

    private Task<Answer> ReconcileAsync(
        Guid source, int version, decimal quantity, Guid? bin = null, string name = Ledger, OrganizationClient? person = null) =>
        (person ?? Admin).PostAsync($"{Sources}/{source}/reconciliations", new
        {
            source = name,
            bins = new[] { new { partId = Filter, binId = bin ?? Shelf, quantity } },
            version,
        });

    /// <summary>Each store that had the filter: on hand and reserved.</summary>
    private async Task<IEnumerable<(string? Name, decimal OnHand, decimal Reserved)>> StoresAsync() =>
        RowsOf(await Admin.ReadAsync($"parts/{Filter}/supply"), "stores")
            .Select(row => (TextOf(row, "name"), NumberOf(row, "onHand"), NumberOf(row, "reserved")));

    private async Task<(Guid Store, Guid Bin)> AddStoreAsync(string name, Guid facility)
    {
        var store = (await SucceedAsync(
            Admin.PostAsync("warehouses", new { facilityId = facility, code = name, name }), HttpStatusCode.Created)).Id;
        return (store, (await SucceedAsync(
            Admin.PostAsync($"warehouses/{store}/bins", new { code = "B-1" }), HttpStatusCode.Created)).Id);
    }
}
