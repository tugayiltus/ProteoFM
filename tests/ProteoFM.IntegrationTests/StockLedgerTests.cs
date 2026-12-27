using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class StockLedgerTests(DatabaseFixture database) : StockTestBase(database)
{
    private static readonly (HttpStatusCode, string) NotEnough = (HttpStatusCode.Conflict, "stock.not_enough");

    private Guid part;
    private Guid store;
    private Guid shelf;
    private Guid other;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        part = await AddPartAsync("BLT-8", new { unitCost = 1.25, currency = "EUR" });
        store = await AddWarehouseAsync("MAIN");
        shelf = await AddBinAsync(store, "A-1");
        other = await AddBinAsync(await AddWarehouseAsync("SIDE"), "B-1");
    }

    [Fact]
    public async Task AReceiptWritesTheLedgerAndTheBalance()
    {
        var answer = await Admin.PostAsync(
            "stock/receive", new { partId = part, binId = shelf, quantity = 12, reason = "Delivery 7" });

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal(12, NumberOf(answer.Body.GetProperty("stock"), "onHand"));
        var line = Assert.Single(ItemsOf(await Admin.ReadAsync($"stock/movements?partId={part}")));
        Assert.Equal(("Receipt", "Delivery 7"), (TextOf(line, "kind"), TextOf(line, "reason")));
        Assert.Equal((12m, 12m, 1.25m), (NumberOf(line, "quantity"), NumberOf(line, "onHandAfter"), NumberOf(line, "unitCost")));
        Assert.Equal(12, NumberOf((await Admin.ReadAsync($"parts/{part}")).GetProperty("part"), "onHand"));
    }

    [Fact]
    public async Task ARepeatedReceiptCountsOnce()
    {
        var key = Guid.NewGuid().ToString();
        var body = new { partId = part, binId = shelf, quantity = 5 };

        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("stock/receive", body, key)).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"), (await Admin.PostAsync("stock/receive", body, key)).Refusal);
        Assert.Equal((5m, 0m), await StockAsync(part, shelf));
        Assert.Equal(1, await MovementsAsync(part));
    }

    /// <summary>U17: parts move from one store to another one.</summary>
    [Fact]
    public async Task ATransferWritesTwoLinesWithOneNumber()
    {
        await ReceiveAsync(part, shelf, 10);

        var moved = await Admin.PostAsync("stock/transfer", Transfer(4));
        var tooMuch = await Admin.PostAsync("stock/transfer", Transfer(7));

        Assert.Equal(HttpStatusCode.OK, moved.Status);
        Assert.Equal(NotEnough, tooMuch.Refusal);
        Assert.Equal(((6m, 0m), (4m, 0m)), (await StockAsync(part, shelf), await StockAsync(part, other)));
        var lines = ItemsOf(await Admin.ReadAsync($"stock/movements?partId={part}"))
            .Where(row => row.GetProperty("transferId").ValueKind != JsonValueKind.Null).ToList();
        Assert.Equal([-4m, 4m], lines.Select(row => NumberOf(row, "quantity")).Order());
        Assert.Single(lines.Select(row => row.GetProperty("transferId").GetGuid()).Distinct());
    }

    /// <summary>S1-T: the database refuses the line that comes in, and the one that went out is gone as well.</summary>
    [Fact]
    public async Task ATransferWhoseSecondLineFailsLeavesNothing()
    {
        await ReceiveAsync(part, shelf, 10);
        var rule = $"refuse_{Guid.NewGuid():N}";
        await Organization.ExecuteAsync(
            $"""
            CREATE FUNCTION platform.{rule}() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'refused'; END $$;
            CREATE TRIGGER {rule} BEFORE INSERT ON org.stock_movements FOR EACH ROW
                WHEN (NEW.tenant_id = '{Organization.Id}' AND NEW.kind = 'TransferIn') EXECUTE FUNCTION platform.{rule}();
            """);
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await Admin.PostAsync("stock/transfer", Transfer(4))).Status);
        }
        finally
        {
            await Organization.ExecuteAsync($"DROP FUNCTION platform.{rule}() CASCADE");
        }

        Assert.Equal(((10m, 0m), (0m, 0m)), (await StockAsync(part, shelf), await StockAsync(part, other)));
        Assert.Equal(1, await MovementsAsync(part));
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("stock/transfer", Transfer(4))).Status);
    }

    [Fact]
    public async Task OnlyOneOfTwoTransfersTakesTheLastUnit()
    {
        await ReceiveAsync(part, shelf, 1);

        // The other bin has a balance already. Adding it would make the requests wait there, not at the bin with the unit.
        await ReceiveAsync(part, other, 2);

        // Both requests wait for the balance at the same moment.
        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.stock_balances WHERE part_id = $1 FOR UPDATE", part);
        var answers = Task.WhenAll(
            Admin.PostAsync("stock/transfer", Transfer(1)), Admin.PostAsync("stock/transfer", Transfer(1)));
        await held.CommitWhenBlockedAsync();

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict], (await answers).Select(answer => answer.Status).Order());
        Assert.Equal(((0m, 0m), (3m, 0m)), (await StockAsync(part, shelf), await StockAsync(part, other)));
    }

    [Fact]
    public async Task ACountWithADifferenceNeedsAReason()
    {
        await ReceiveAsync(part, shelf, 10);

        var silent = await Admin.PostAsync("stock/count", new { partId = part, binId = shelf, counted = 8 });
        var explained = await Admin.PostAsync(
            "stock/count", new { partId = part, binId = shelf, counted = 8, reason = "Two were broken." });
        var same = await Admin.PostAsync("stock/count", new { partId = part, binId = shelf, counted = 8 });

        Assert.Equal(["reason"], silent.Fields);
        Assert.Equal(-2, NumberOf(explained.Body.GetProperty("movement"), "quantity"));
        Assert.Equal((HttpStatusCode.OK, JsonValueKind.Null), (same.Status, same.Body.GetProperty("movement").ValueKind));
        Assert.Equal((8m, 0m), await StockAsync(part, shelf));
        Assert.Equal(2, await MovementsAsync(part));
    }

    [Fact]
    public async Task AQuantityFitsTheUnitOfThePart()
    {
        var cable = await AddPartAsync("CBL", new { unit = "Meter" });

        foreach (var quantity in new[] { 0, -1, 0.5m })
        {
            var refused = await Admin.PostAsync("stock/receive", new { partId = part, binId = shelf, quantity });
            Assert.Equal(["quantity"], refused.Fields);
        }

        await ReceiveAsync(cable, shelf, 0.125m);
        Assert.Equal((0.125m, 0m), await StockAsync(cable, shelf));
        Assert.Equal(0, await MovementsAsync(part));
    }

    /// <summary>E10-T: looking a part up is a question, and whoever may only look cannot change a quantity.</summary>
    [Fact]
    public async Task AScanNeverMovesStock()
    {
        await ReceiveAsync(part, shelf, 3);
        var technician = await SignInAsync("tech", Role.Technician);

        Assert.Equal("BLT-8", TextOf(await technician.Client.ReadAsync("parts/lookup?code=blt-8"), "sku"));
        await technician.Client.ReadAsync($"stock?partId={part}");

        foreach (var (path, body) in Writes())
        {
            Assert.Equal(Forbidden, (await technician.Client.PostAsync(path, body)).Refusal);
        }

        Assert.Equal(1, await MovementsAsync(part));
        Assert.Equal((3m, 0m), await StockAsync(part, shelf));
    }

    [Fact]
    public async Task EachRoleMovesOnlyWhatItMay()
    {
        await ReceiveAsync(part, shelf, 5);
        foreach (var (role, writes) in new[]
        {
            (Role.StoreKeeper, true), (Role.FacilityAdmin, true), (Role.Planner, false), (Role.Requester, false),
        })
        {
            var person = await SignInAsync(role.ToString().ToUpperInvariant(), role);
            foreach (var (path, body) in Writes())
            {
                var answer = await person.Client.PostAsync(path, body);
                Assert.True(
                    answer.Status == (writes ? HttpStatusCode.OK : HttpStatusCode.Forbidden), $"{role} {path}: {answer.Status}");
            }
        }
    }

    [Fact]
    public async Task TheStoresOfAnotherFacilityStayClosed()
    {
        var north = await Admin.AddFacilityAsync("NORTH");
        var far = await AddBinAsync(await AddWarehouseAsync("FAR", north), "F-1");
        await ReceiveAsync(part, far, 7);
        await ReceiveAsync(part, shelf, 2);
        var keeper = (await SignInAtAsync("keeper", Organization.FacilityId, Role.StoreKeeper)).Client;

        var receive = await keeper.PostAsync("stock/receive", new { partId = part, binId = far, quantity = 1 });
        var take = await keeper.PostAsync(
            "stock/transfer", new { partId = part, fromBinId = far, toBinId = shelf, quantity = 1 });
        var give = await keeper.PostAsync(
            "stock/transfer", new { partId = part, fromBinId = shelf, toBinId = far, quantity = 1 });

        Assert.Equal(["binId"], receive.Fields);
        Assert.Equal(["fromBinId"], take.Fields);
        Assert.Equal(["toBinId"], give.Fields);
        Assert.Equal(shelf, Assert.Single(ItemsOf(await keeper.ReadAsync("stock"))).GetProperty("binId").GetGuid());
        Assert.Single(ItemsOf(await keeper.ReadAsync("stock/movements")));
        Assert.Equal(2, NumberOf((await keeper.ReadAsync($"parts/{part}")).GetProperty("part"), "onHand"));
    }

    [Fact]
    public async Task AStoreWithPartsCannotClose()
    {
        await ReceiveAsync(part, shelf, 1);
        var closed = new { code = "MAIN", name = "Main", isActive = false, version = 1 };

        var refused = await Admin.PutAsync($"warehouses/{store}", closed);
        await Admin.PostAsync("stock/transfer", Transfer(1));
        var accepted = await Admin.PutAsync($"warehouses/{store}", closed);
        var late = await Admin.PostAsync("stock/receive", new { partId = part, binId = shelf, quantity = 1 });

        Assert.Equal((HttpStatusCode.Conflict, "warehouse.not_empty"), refused.Refusal);
        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.Equal((HttpStatusCode.Conflict, "warehouse.inactive"), late.Refusal);
    }

    [Fact]
    public async Task AnInactivePartIsNotReceivedAndItsUnitStays()
    {
        await ReceiveAsync(part, shelf, 1);

        var unit = await Admin.PutAsync($"parts/{part}", PartOf("BLT-8", new { unit = "Box", isActive = true, version = 1 }));
        var ended = await Admin.PutAsync($"parts/{part}", PartOf("BLT-8", new { isActive = false, version = 1 }));
        var receive = await Admin.PostAsync("stock/receive", new { partId = part, binId = shelf, quantity = 1 });

        Assert.Equal((HttpStatusCode.Conflict, "part.unit_in_use"), unit.Refusal);
        Assert.Equal(HttpStatusCode.OK, ended.Status);
        Assert.Equal((HttpStatusCode.Conflict, "part.inactive"), receive.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("stock/transfer", Transfer(1))).Status);
    }

    [Fact]
    public async Task PartsAreFoundAndCountedByStoreAndBin()
    {
        await AddPartAsync("EMPTY");
        await ReceiveAsync(part, shelf, 1);
        await ReceiveAsync(part, other, 1);

        Assert.Equal(["BLT-8"], await SkusAsync(Admin, "?search=a-1"));
        Assert.Equal(["BLT-8"], await SkusAsync(Admin, "?search=store%20main"));
        Assert.Equal(["BLT-8"], await SkusAsync(Admin, $"?warehouseId={store}"));
        Assert.Equal(["BLT-8"], await SkusAsync(Admin, $"?binId={shelf}"));
        Assert.Equal(["Store MAIN", "Store SIDE"], await GroupsAsync("Warehouse"));
        Assert.Equal(["A-1", "B-1"], await GroupsAsync("Bin"));
    }

    [Theory]
    [InlineData("proteofm_api")]
    [InlineData("proteofm_worker")]
    public async Task NoRoleOfTheApplicationChangesALine(string role)
    {
        var allowed = await Organization.ExecuteAsync(
            "SELECT has_any_column_privilege($1, 'org.stock_movements', 'UPDATE') "
            + "OR has_table_privilege($1, 'org.stock_movements', 'DELETE') "
            + "OR has_table_privilege($1, 'org.stock_movements', 'TRUNCATE')", role);

        Assert.Equal(false, allowed);
    }

    private object Transfer(decimal quantity) =>
        new { partId = part, fromBinId = shelf, toBinId = other, quantity };

    private IEnumerable<(string Path, object Body)> Writes() =>
    [
        ("stock/receive", new { partId = part, binId = shelf, quantity = 1 }),
        ("stock/transfer", Transfer(1)),
        ("stock/count", new { partId = part, binId = shelf, counted = 9, reason = "Counted." }),
    ];

    private async Task<IReadOnlyList<string?>> GroupsAsync(string by) =>
        [.. ItemsOf(await Admin.ReadAsync($"parts/groups?by={by}")).Select(row => TextOf(row, "name"))];
}
