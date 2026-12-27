using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class WorkPartTests(DatabaseFixture database) : StockTestBase(database)
{
    private static readonly (HttpStatusCode, string) NotEnough = (HttpStatusCode.Conflict, "stock.not_enough");
    private static readonly (HttpStatusCode, string) ReturnTooLarge = (HttpStatusCode.Conflict, "stock.return_too_large");
    private static readonly (HttpStatusCode, string) ReservationClosed =
        (HttpStatusCode.Conflict, "stock.reservation_closed");

    private Person technician = null!;
    private Guid part;
    private Guid shelf;
    private Guid work;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        part = await AddPartAsync("BLT-8", new { unitCost = 1.25, currency = "EUR" });
        shelf = await AddBinAsync(await AddWarehouseAsync("MAIN"), "A-1");
        technician = await SignInAsync("tech", Role.Technician);
        work = await CreateWorkAsync(technician.Member);
    }

    /// <summary>U19: work says what it needs, holds it, and uses it up. None of the three changes another one.</summary>
    [Fact]
    public async Task NeededReservedAndUsedAreThreeFacts()
    {
        await ReceiveAsync(part, shelf, 10);

        var needed = await NeedAsync(technician.Client, 5, version: 0);
        var reservation = await ReserveAsync(technician.Client, work, 4);
        var issued = await IssueAsync(Admin, reservation, 3);
        var returned = await ReturnAsync(Admin, LineOf(issued), 1);

        Assert.All(new[] { needed, issued, returned }, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        var parts = await technician.Client.ReadAsync($"work-orders/{work}/parts");
        var row = Assert.Single(parts.GetProperty("parts").EnumerateArray());
        Assert.Equal((5m, 1m, 2m), (NumberOf(row, "needed"), NumberOf(row, "reserved"), NumberOf(row, "used")));
        Assert.Equal(7, NumberOf(row, "available"));
        Assert.Equal(1, NumberOf(Assert.Single(parts.GetProperty("reservations").EnumerateArray()), "remaining"));
        Assert.Equal((8m, 1m), await StockAsync(part, shelf));

        // What the technician may not see is empty for them, and there for the planner.
        Assert.Equal(JsonValueKind.Null, row.GetProperty("unitCost").ValueKind);
        var planned = (await Admin.ReadAsync($"work-orders/{work}/parts")).GetProperty("parts")[0];
        Assert.Equal(1.25m, NumberOf(planned, "unitCost"));

        var lines = ItemsOf(await Admin.ReadAsync($"stock/movements?workOrderId={work}"));
        Assert.Equal(["Return", "Issue"], lines.Select(line => TextOf(line, "kind")));
        Assert.Equal((-3m, 1m), (NumberOf(lines[1], "quantity"), NumberOf(lines[1], "returned")));
    }

    [Fact]
    public async Task ANeedOfAnOlderVersionIsRefused()
    {
        Assert.Equal(HttpStatusCode.OK, (await NeedAsync(Admin, 2, version: 0)).Status);

        Assert.Equal(Outdated, (await NeedAsync(Admin, 3, version: 0)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await NeedAsync(Admin, 0, version: 1)).Status);
        Assert.Equal(["quantity"], (await NeedAsync(Admin, 0.5m, version: 2)).Fields);
    }

    /// <summary>S1-T: two pieces of work ask for the last unit at the same moment, and exactly one gets it.</summary>
    [Fact]
    public async Task OnlyOneOfTwoReservationsHoldsTheLastUnit()
    {
        await ReceiveAsync(part, shelf, 1);
        var other = await CreateWorkAsync();

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.stock_balances WHERE part_id = $1 FOR UPDATE", part);
        var answers = Task.WhenAll(
            Admin.PostAsync("stock/reserve", Reservation(work, 1)), Admin.PostAsync("stock/reserve", Reservation(other, 1)));
        await held.CommitWhenBlockedAsync();

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.Conflict], (await answers).Select(answer => answer.Status).Order());
        Assert.Equal(NotEnough, (await answers).Single(answer => answer.Status == HttpStatusCode.Conflict).Refusal);
        Assert.Equal((1m, 1m), await StockAsync(part, shelf));
    }

    /// <summary>S1-T: the same return twice brings the parts back once, with and without the same key.</summary>
    [Fact]
    public async Task ARepeatedReturnCountsOnce()
    {
        await ReceiveAsync(part, shelf, 3);
        var line = LineOf(await IssueAsync(Admin, await ReserveAsync(Admin, work, 2), 2));
        var key = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.OK, (await ReturnAsync(Admin, line, 2, key)).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"), (await ReturnAsync(Admin, line, 2, key)).Refusal);
        Assert.Equal(ReturnTooLarge, (await ReturnAsync(Admin, line, 2)).Refusal);
        Assert.Equal((3m, 0m), await StockAsync(part, shelf));
        Assert.Equal(3, await MovementsAsync(part));
    }

    [Fact]
    public async Task TwoReturnsAtTheSameMomentNeverExceedTheIssue()
    {
        await ReceiveAsync(part, shelf, 1);
        var line = LineOf(await IssueAsync(Admin, await ReserveAsync(Admin, work, 1), 1));

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.work_orders WHERE id = $1 FOR UPDATE", work);
        var answers = Task.WhenAll(ReturnAsync(Admin, line, 1), ReturnAsync(Admin, line, 1));
        await held.CommitWhenBlockedAsync();

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict], (await answers).Select(answer => answer.Status).Order());
        Assert.Equal((1m, 0m), await StockAsync(part, shelf));
    }

    [Fact]
    public async Task ClosedWorkHoldsNothingAndStillReturnsWhatItDidNotUse()
    {
        await ReceiveAsync(part, shelf, 5);
        var reservation = await ReserveAsync(Admin, work, 4);
        var line = LineOf(await IssueAsync(Admin, reservation, 3));

        await ActAsync(technician.Client, work, "start");
        await ActAsync(technician.Client, work, "submit", version => new { version, solution = "Done." });
        await ActAsync(Admin, work, "close");

        Assert.Equal((2m, 0m), await StockAsync(part, shelf));
        Assert.Equal(ReservationClosed, (await IssueAsync(Admin, reservation, 1)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "work_order.wrong_status"),
            (await Admin.PostAsync("stock/reserve", Reservation(work, 1))).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ReturnAsync(Admin, line, 2)).Status);
        Assert.Equal(ReturnTooLarge, (await ReturnAsync(Admin, line, 2)).Refusal);
        Assert.Equal((4m, 0m), await StockAsync(part, shelf));
    }

    [Fact]
    public async Task CancelledWorkGivesBackEveryPartItHeld()
    {
        var second = await AddPartAsync("NUT-8");
        var other = await AddBinAsync(await AddWarehouseAsync("SIDE"), "B-1");
        await ReceiveAsync(part, shelf, 5);
        await ReceiveAsync(part, other, 5);
        await ReceiveAsync(second, shelf, 5);
        await ReserveAsync(Admin, work, 1);
        await ReserveAsync(Admin, work, 2);
        foreach (var (what, where) in new[] { (part, other), (second, shelf) })
        {
            var held = await Admin.PostAsync(
                "stock/reserve", new { workOrderId = work, partId = what, binId = where, quantity = 3 });
            Assert.Equal(HttpStatusCode.Created, held.Status);
        }

        await ActAsync(Admin, work, "cancel", version => new { version, reason = "Not needed." });

        Assert.Equal((5m, 0m), await StockAsync(part, shelf));
        Assert.Equal((5m, 0m), await StockAsync(part, other));
        Assert.Equal((5m, 0m), await StockAsync(second, shelf));
        Assert.Empty(ItemsOf(await Admin.ReadAsync("stock/reservations?isOpen=true")));
        Assert.Equal(4, ItemsOf(await Admin.ReadAsync("stock/reservations?isOpen=false")).Count);
    }

    [Fact]
    public async Task WhatIsReservedStaysInTheBin()
    {
        await ReceiveAsync(part, shelf, 5);
        var other = await AddBinAsync(await AddWarehouseAsync("SIDE"), "B-1");
        var reservation = await ReserveAsync(Admin, work, 4);

        var transfer = await Admin.PostAsync(
            "stock/transfer", new { partId = part, fromBinId = shelf, toBinId = other, quantity = 2 });
        var count = await Admin.PostAsync(
            "stock/count", new { partId = part, binId = shelf, counted = 3, reason = "Counted." });
        var tooMuch = await IssueAsync(Admin, reservation, 5);

        Assert.Equal(NotEnough, transfer.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "stock.below_reserved"), count.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "stock.not_reserved"), tooMuch.Refusal);

        var released = await Admin.PostAsync($"stock/reservations/{reservation}/release", new { });
        Assert.Equal((HttpStatusCode.OK, 0m), (released.Status, NumberOf(released.Body, "remaining")));
        Assert.Equal(ReservationClosed, (await Admin.PostAsync($"stock/reservations/{reservation}/release", new { })).Refusal);
        Assert.Equal((5m, 0m), await StockAsync(part, shelf));
    }

    [Fact]
    public async Task OnlyTheirOwnWorkAsksForParts()
    {
        await ReceiveAsync(part, shelf, 5);
        var other = await SignInAsync("other", Role.Technician);
        var requester = await SignInAsync("req", Role.Requester);

        Assert.Equal(NotFound, (await other.Client.PostAsync("stock/reserve", Reservation(work, 1))).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"work-orders/{work}/parts")).Refusal);
        Assert.Equal(Forbidden, (await requester.Client.PostAsync("stock/reserve", Reservation(work, 1))).Refusal);
        var own = await ReserveAsync(technician.Client, work, 1);
        Assert.Equal(NotFound, (await other.Client.PostAsync($"stock/reservations/{own}/release", new { })).Refusal);
        Assert.Equal(Forbidden, (await IssueAsync(technician.Client, own, 1)).Refusal);
        Assert.Equal((5m, 1m), await StockAsync(part, shelf));
    }

    [Fact]
    public async Task WorkTakesPartsOnlyFromItsOwnFacility()
    {
        var far = await AddBinAsync(await AddWarehouseAsync("FAR", await Admin.AddFacilityAsync("NORTH")), "F-1");
        await ReceiveAsync(part, far, 5);

        var refused = await Admin.PostAsync(
            "stock/reserve", new { workOrderId = work, partId = part, binId = far, quantity = 1 });

        Assert.Equal(["binId"], refused.Fields);
        Assert.Equal((5m, 0m), await StockAsync(part, far));
    }

    /// <summary>A store keeper sees no work. They hand out what is held, and learn neither its number nor its title.</summary>
    [Fact]
    public async Task AStoreKeeperHandsOutWithoutSeeingTheWork()
    {
        await ReceiveAsync(part, shelf, 5);
        var reservation = await ReserveAsync(technician.Client, work, 2);
        var keeper = (await SignInAsync("keeper", Role.StoreKeeper)).Client;

        var row = Assert.Single(ItemsOf(await keeper.ReadAsync("stock/reservations?isOpen=true")));
        var issued = await IssueAsync(keeper, reservation, 2);
        var line = ItemsOf(await keeper.ReadAsync("stock/movements"))[0];

        Assert.Equal(reservation, row.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, issued.Status);
        Assert.Equal("Issue", TextOf(line, "kind"));
        foreach (var hidden in new[] { row, line, issued.Body.GetProperty("movement") })
        {
            Assert.Equal(JsonValueKind.Null, hidden.GetProperty("workOrderId").ValueKind);
            Assert.Equal(JsonValueKind.Null, hidden.GetProperty("workOrderNumber").ValueKind);
        }

        // The filter does not confirm either that this work used something.
        Assert.Empty(ItemsOf(await keeper.ReadAsync($"stock/reservations?workOrderId={work}")));
        Assert.Empty(ItemsOf(await keeper.ReadAsync($"stock/movements?workOrderId={work}")));
        Assert.Equal(HttpStatusCode.OK, (await ReturnAsync(keeper, LineOf(issued), 1)).Status);
    }

    /// <summary>Sensitive work is not even hinted at: no line, no reservation, and the same answer as for nothing.</summary>
    [Fact]
    public async Task TheStockNeverTellsOfHiddenSensitiveWork()
    {
        await ReceiveAsync(part, shelf, 5);
        var handler = await SignInAsync("handler", Role.Planner);
        var category = (await Admin.PostAsync("request-categories", new { name = "Private", priority = "High" })).Id;
        var secret = (await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Private",
            description = "Private.",
        })).Id;
        var reservation = await ReserveAsync(Admin, secret, 3);
        var line = LineOf(await IssueAsync(Admin, reservation, 1));
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member))).Status);
        var keeper = (await SignInAsync("keeper", Role.StoreKeeper)).Client;

        foreach (var person in new[] { Admin, keeper })
        {
            Assert.Empty(ItemsOf(await person.ReadAsync("stock/reservations")));
            Assert.Equal("Receipt", TextOf(Assert.Single(ItemsOf(await person.ReadAsync("stock/movements"))), "kind"));
            Assert.Equal(["reservationId"], (await IssueAsync(person, reservation, 1)).Fields);
            Assert.Equal(["issueId"], (await ReturnAsync(person, line, 1)).Fields);
        }

        Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{secret}/parts")).Refusal);
        Assert.Equal(NotFound, (await Admin.PostAsync($"stock/reservations/{reservation}/release", new { })).Refusal);
        Assert.Equal(
            secret, Assert.Single(ItemsOf(await handler.Client.ReadAsync("stock/reservations")))
                .GetProperty("workOrderId").GetGuid());
        Assert.Equal(2, ItemsOf(await handler.Client.ReadAsync("stock/movements")).Count);
        Assert.Equal((4m, 2m), await StockAsync(part, shelf));
    }

    /// <summary>
    /// A limit by work type hides the use of parts as completely as sensitive work (ADR-0054). It holds for a store keeper too.
    /// The totals stay true, because whoever counts a shelf needs them (ADR-0059).
    /// </summary>
    [Fact]
    public async Task TheStockNeverTellsOfWorkOutsideALimitByType()
    {
        await ReceiveAsync(part, shelf, 5);
        Assert.Equal(HttpStatusCode.OK, (await NeedAsync(Admin, 4, 0)).Status);
        var reservation = await ReserveAsync(Admin, work, 3);
        var line = LineOf(await IssueAsync(Admin, reservation, 1));
        var planner = await SignInAsync("planner", Role.Planner);
        var keeper = await SignInAsync("keeper", Role.StoreKeeper);

        // Both hear of it before the limit. Otherwise an empty answer would prove nothing.
        foreach (var person in new[] { planner, keeper })
        {
            Assert.Single(ItemsOf(await person.Client.ReadAsync("stock/reservations")));
            Assert.Equal(2, ItemsOf(await person.Client.ReadAsync("stock/movements")).Count);
        }

        Assert.Equal(HttpStatusCode.OK, (await planner.Client.GetAsync($"work-orders/{work}/parts")).Status);
        foreach (var person in new[] { planner, keeper })
        {
            await LimitToAsync(person.Member, "calibration");

            Assert.Empty(ItemsOf(await person.Client.ReadAsync("stock/reservations")));
            Assert.Empty(ItemsOf(await person.Client.ReadAsync($"stock/reservations?workOrderId={work}")));
            Assert.Equal(
                "Receipt", TextOf(Assert.Single(ItemsOf(await person.Client.ReadAsync("stock/movements"))), "kind"));
            Assert.Empty(ItemsOf(await person.Client.ReadAsync($"stock/movements?workOrderId={work}")));
        }

        Assert.Equal(["reservationId"], (await IssueAsync(keeper.Client, reservation, 1)).Fields);
        Assert.Equal(["issueId"], (await ReturnAsync(keeper.Client, line, 1)).Fields);
        Assert.Equal(NotFound, (await planner.Client.GetAsync($"work-orders/{work}/parts")).Refusal);
        Assert.Equal(NotFound, (await NeedAsync(planner.Client, 5, 1)).Refusal);
        Assert.Equal(NotFound, (await planner.Client.PostAsync("stock/reserve", Reservation(work, 1))).Refusal);
        Assert.Equal(
            NotFound, (await planner.Client.PostAsync($"stock/reservations/{reservation}/release", new { })).Refusal);
        Assert.Equal((4m, 2m), await StockAsync(part, shelf));
    }

    private static Guid LineOf(Answer issue) => issue.Body.GetProperty("movement").GetProperty("id").GetGuid();

    private object Reservation(Guid workOrder, decimal quantity) =>
        new { workOrderId = workOrder, partId = part, binId = shelf, quantity };

    private Task<Answer> NeedAsync(OrganizationClient person, decimal quantity, int version) =>
        person.PutAsync($"work-orders/{work}/parts/{part}", new { quantity, version });

    private async Task<Guid> ReserveAsync(OrganizationClient person, Guid workOrder, decimal quantity)
    {
        var held = await person.PostAsync("stock/reserve", Reservation(workOrder, quantity));
        Assert.True(held.Status == HttpStatusCode.Created, $"reserve: {held.Status} {held.Body}");
        return held.Id;
    }

    private static Task<Answer> IssueAsync(OrganizationClient person, Guid reservation, decimal quantity) =>
        person.PostAsync("stock/issue", new { reservationId = reservation, quantity });

    private Task<Answer> ReturnAsync(OrganizationClient person, Guid issue, decimal quantity, string? key = null) =>
        person.PostAsync("stock/return", new { issueId = issue, binId = shelf, quantity }, key);
}
