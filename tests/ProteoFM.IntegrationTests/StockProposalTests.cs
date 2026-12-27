using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// U18: a part that runs low leads to one proposed order, and a person decides about it. Runs alone, because the worker takes
/// the events and the stock of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class StockProposalTests(DatabaseFixture database, MailFixture mail)
    : StockTestBase(database), IClassFixture<MailFixture>
{
    private static readonly (HttpStatusCode, string) Decided = (HttpStatusCode.Conflict, "stock.proposal_decided");

    private Guid part;
    private Guid shelf;
    private Person keeper = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync("UPDATE org.stock_balances SET check_due_at = NULL WHERE check_due_at IS NOT NULL");
        part = await AddPartAsync("FLT-1", new { reorderPoint = 5, maximumStock = 20 });
        shelf = await AddBinAsync(await AddWarehouseAsync("MAIN"), "A-1");
        keeper = await SignInAsync("keeper", Role.StoreKeeper);
    }

    /// <summary>S1-E: the same event again, and even another movement, leave the one open proposal as it is.</summary>
    [Fact]
    public async Task ALowStockIsProposedOnceHoweverOftenItIsReported()
    {
        await ReceiveAsync(part, shelf, 3);

        Assert.Equal(1, await SweepAsync());
        await RepeatAsync();
        Assert.Equal(1, await SweepAsync());
        await ReceiveAsync(part, shelf, 1);
        await SweepAsync();

        var row = Assert.Single(await ProposalsAsync());
        Assert.Equal("Open", TextOf(row, "state"));
        Assert.Equal(
            (17m, 3m, 0m, 0m, 20m),
            (NumberOf(row, "quantity"), NumberOf(row, "onHand"), NumberOf(row, "reserved"), NumberOf(row, "openOrders"),
                NumberOf(row, "target")));
        Assert.Equal(0, await SweepAsync());
    }

    /// <summary>S1-E: while an open order covers the target there is no second draft.</summary>
    [Fact]
    public async Task AnOpenOrderThatCoversTheTargetLeavesNothingToPropose()
    {
        await ReceiveAsync(part, shelf, 3);

        await SweepAsync(ordered: 17);
        Assert.Empty(await ProposalsAsync());

        // An order that is too small counts too: only the rest is proposed.
        await RepeatAsync();
        await SweepAsync(ordered: 1);
        var row = Assert.Single(await ProposalsAsync());
        Assert.Equal((16m, 1m), (NumberOf(row, "quantity"), NumberOf(row, "openOrders")));
    }

    [Fact]
    public async Task EnoughStockAndRetiredPartsLeadToNoProposal()
    {
        await ReceiveAsync(part, shelf, 5);
        await SweepAsync();
        Assert.Empty(await ProposalsAsync());

        await Organization.ExecuteAsync("UPDATE org.parts SET reorder_point = 10, is_active = false WHERE id = $1", part);
        await RepeatAsync();
        await SweepAsync();
        Assert.Empty(await ProposalsAsync());
    }

    /// <summary>A store that is out of use needs nothing. What it lacks is proposed as soon as it is used again.</summary>
    [Fact]
    public async Task AStoreThatComesBackIsComparedAgain()
    {
        var store = await AddWarehouseAsync("SIDE");
        var bin = await AddBinAsync(store, "B-1");
        await ReceiveAsync(part, bin, 3);
        await CountAsync(bin, 0);
        await UseAsync(store, isActive: false, version: 1);
        await SweepAsync();
        Assert.Empty(await ProposalsAsync());

        await UseAsync(store, isActive: true, version: 2);
        await SweepAsync();

        var row = Assert.Single(await ProposalsAsync());
        Assert.Equal((store, 20m), (row.GetProperty("warehouseId").GetGuid(), NumberOf(row, "quantity")));
    }

    /// <summary>What work holds is not available any more, although it still lies in the bin.</summary>
    [Fact]
    public async Task WhatIsReservedCountsAsGone()
    {
        await ReceiveAsync(part, shelf, 6);
        var held = await Admin.PostAsync(
            "stock/reserve",
            new { workOrderId = await CreateWorkAsync(), partId = part, binId = shelf, quantity = 2 });
        Assert.Equal(HttpStatusCode.Created, held.Status);

        await SweepAsync();

        var row = Assert.Single(await ProposalsAsync());
        Assert.Equal((16m, 6m, 2m), (NumberOf(row, "quantity"), NumberOf(row, "onHand"), NumberOf(row, "reserved")));
    }

    [Fact]
    public async Task TwoWorkersAtTheSameMomentProposeOnce()
    {
        await ReceiveAsync(part, shelf, 3);

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.stock_balances WHERE part_id = $1 FOR UPDATE", part);
        var runs = Task.WhenAll(SweepAsync(), SweepAsync());
        await held.CommitWhenBlockedAsync();

        Assert.Equal(1, (await runs).Sum());
        Assert.Single(await ProposalsAsync());
    }

    /// <summary>
    /// Whoever changes a part holds it and then wants its stock. So a worker that still waits for the part must not hold the
    /// stock, or both would wait for each other.
    /// </summary>
    [Fact]
    public async Task AWorkerThatWaitsForThePartDoesNotHoldItsStock()
    {
        await ReceiveAsync(part, shelf, 3);

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.parts WHERE id = $1 FOR UPDATE", part);
        var run = SweepAsync();
        await held.ChangeWhenBlockedAsync(
            "SELECT 1 FROM org.stock_balances WHERE part_id = $1 FOR UPDATE NOWAIT", part);

        Assert.Equal(1, await run);
        Assert.Single(await ProposalsAsync());
    }

    [Fact]
    public async Task WhoeverReceivesGoodsHearsOfItUnlessTheyDoNotWantTo()
    {
        var quiet = await SignInAsync("quiet", Role.StoreKeeper);
        var technician = await SignInAsync("tech", Role.Technician);
        var saved = await quiet.Client.PutAsync(
            "notification-preferences",
            new { comments = true, mentions = true, overdue = true, status = true, email = true, stock = false });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.False((await quiet.Client.ReadAsync("notification-preferences")).GetProperty("stock").GetBoolean());

        await ReceiveAsync(part, shelf, 3);
        await SweepAsync();
        await DeliverAsync();

        Assert.Equal(["StockLow"], await KindsAsync(keeper));
        Assert.Empty(await KindsAsync(quiet));
        Assert.Empty(await KindsAsync(technician));
        var sent = Assert.Single(await mail.WaitAsync(keeper.Email, 1));
        Assert.Contains("runs low", sent.Text, StringComparison.Ordinal);
        Assert.Empty(await mail.ReadAsync(quiet.Email));
    }

    /// <summary>U18: accepting it notes the decision. It moves no stock, and nobody decides twice.</summary>
    [Fact]
    public async Task AProposalIsAcceptedOnce()
    {
        var id = await ProposeAsync();

        var accepted = await AcceptAsync(keeper.Client, id, version: 1);

        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.Equal("Accepted", TextOf(accepted.Body, "state"));
        Assert.NotNull(TextOf(accepted.Body, "decidedBy"));
        Assert.False(accepted.Body.GetProperty("mayDecide").GetBoolean());
        Assert.Equal(Decided, (await AcceptAsync(Admin, id, version: 2)).Refusal);
        Assert.Equal(Decided, (await DismissAsync(Admin, id, 2, "Too late.")).Refusal);
        Assert.Equal((3m, 0m), await StockAsync(part, shelf));
    }

    /// <summary>U18: an accepted proposal asks for a purchase and orders nothing. The open request counts, so nothing doubles.</summary>
    [Fact]
    public async Task AnAcceptedProposalAsksForAPurchaseAndOrdersNothing()
    {
        await ReceiveAsync(part, shelf, 3);
        Assert.Equal(1, await SweepAsync(ordered: null));
        Assert.Empty(ItemsOf(await Admin.ReadAsync("purchase-requests")));

        var id = Assert.Single(await ProposalsAsync()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(keeper.Client, id, version: 1)).Status);

        var request = Assert.Single(ItemsOf(await Admin.ReadAsync("purchase-requests")));
        Assert.Equal(("Open", 17m), (TextOf(request, "state"), NumberOf(request, "quantity")));
        Assert.True(request.GetProperty("isFromStock").GetBoolean());
        Assert.Empty(ItemsOf(await Admin.ReadAsync("purchase-orders")));
        await RepeatAsync();
        await SweepAsync(ordered: null);
        Assert.Empty(ItemsOf(await Admin.ReadAsync("stock/proposals?state=Open")));
    }

    [Fact]
    public async Task AProposalIsDismissedForAReasonAndCanComeBack()
    {
        var id = await ProposeAsync();

        Assert.Equal(["reason"], (await DismissAsync(keeper.Client, id, 1, " ")).Fields);
        Assert.Equal(Outdated, (await DismissAsync(keeper.Client, id, 4, "Not used any more.")).Refusal);
        var dismissed = await DismissAsync(keeper.Client, id, 1, "Not used any more.");
        Assert.Equal(HttpStatusCode.OK, dismissed.Status);
        Assert.Equal("Not used any more.", TextOf(dismissed.Body, "reason"));

        await RepeatAsync();
        await SweepAsync();

        Assert.Single(ItemsOf(await Admin.ReadAsync("stock/proposals?state=Dismissed")));
        Assert.NotEqual(
            id, Assert.Single(ItemsOf(await Admin.ReadAsync("stock/proposals?state=Open"))).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task TwoDecisionsAtTheSameMomentLeaveOne()
    {
        var id = await ProposeAsync();

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.stock_proposals WHERE id = $1 FOR UPDATE", id);
        var answers = Task.WhenAll(
            AcceptAsync(keeper.Client, id, version: 1), DismissAsync(Admin, id, 1, "Not needed."));
        await held.CommitWhenBlockedAsync();

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict], (await answers).Select(answer => answer.Status).Order());
    }

    /// <summary>A technician reads it and cannot decide. Somebody from another facility does not learn of it.</summary>
    [Fact]
    public async Task OnlyWhoeverReceivesGoodsThereDecides()
    {
        var id = await ProposeAsync();
        var technician = (await SignInAsync("tech", Role.Technician)).Client;
        var far = (await SignInAtAsync("far", await Admin.AddFacilityAsync("NORTH"), Role.StoreKeeper)).Client;
        var requester = (await SignInAsync("guest", Role.Requester)).Client;

        var row = Assert.Single(ItemsOf(await technician.ReadAsync("stock/proposals")));
        Assert.False(row.GetProperty("mayDecide").GetBoolean());
        Assert.Equal(Forbidden, (await AcceptAsync(technician, id, version: 1)).Refusal);
        Assert.Empty(ItemsOf(await far.ReadAsync("stock/proposals")));
        Assert.Equal(NotFound, (await far.GetAsync($"stock/proposals/{id}")).Refusal);
        Assert.Equal(NotFound, (await AcceptAsync(far, id, version: 1)).Refusal);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.GetAsync("stock/proposals")).Status);
        Assert.Equal("Open", TextOf(await Admin.ReadAsync($"stock/proposals/{id}"), "state"));
    }

    private async Task CountAsync(Guid bin, decimal counted)
    {
        var answer = await Admin.PostAsync(
            "stock/count", new { partId = part, binId = bin, counted, reason = "Everything is gone." });
        Assert.Equal(HttpStatusCode.OK, answer.Status);
    }

    private async Task UseAsync(Guid store, bool isActive, int version)
    {
        var answer = await Admin.PutAsync($"warehouses/{store}", new { code = "SIDE", name = "Side", isActive, version });
        Assert.Equal(HttpStatusCode.OK, answer.Status);
    }

    private async Task<Guid> ProposeAsync()
    {
        await ReceiveAsync(part, shelf, 3);
        await SweepAsync();
        return Assert.Single(await ProposalsAsync()).GetProperty("id").GetGuid();
    }

    private async Task<IReadOnlyList<JsonElement>> ProposalsAsync() =>
        ItemsOf(await Admin.ReadAsync($"stock/proposals?partId={part}"));

    private static Task<Answer> AcceptAsync(OrganizationClient person, Guid id, int version) =>
        person.PostAsync($"stock/proposals/{id}/accept", new { version });

    private static Task<Answer> DismissAsync(OrganizationClient person, Guid id, int version, string reason) =>
        person.PostAsync($"stock/proposals/{id}/dismiss", new { version, reason });

    /// <summary>The same report again: the stock is due for the comparison although nothing moved.</summary>
    private Task<object?> RepeatAsync() =>
        Organization.ExecuteAsync("UPDATE org.stock_balances SET check_due_at = now() WHERE part_id = $1", part);

    private static async Task<IReadOnlyList<string?>> KindsAsync(Person person) =>
        [.. ItemsOf(await person.Client.ReadAsync("notifications")).Select(row => TextOf(row, "kind"))];

    private async Task<int> SweepAsync(decimal? ordered = 0)
    {
        await using var worker = CreateWorker(ordered);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        var count = await worker.GetRequiredService<StockSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be compared", StringComparison.Ordinal));
        return count;
    }

    private async Task DeliverAsync()
    {
        await using var worker = CreateWorker(0);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    /// <param name="ordered">What is on order. Null takes the purchases as they are.</param>
    private ServiceProvider CreateWorker(decimal? ordered)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing()
            .AddDueSweep();
        if (ordered is { } quantity)
        {
            services.AddScoped<IOpenOrders>(_ => new Ordered(quantity));
        }

        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Stands for the purchases in a test that is only about the comparison.</summary>
    private sealed class Ordered(decimal quantity) : IOpenOrders
    {
        public Task<decimal> QuantityAsync(Guid partId, Guid warehouseId, CancellationToken cancellationToken) =>
            Task.FromResult(quantity);
    }
}
