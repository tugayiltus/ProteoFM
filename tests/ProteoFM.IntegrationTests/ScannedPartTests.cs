using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ScannedPartTests(DatabaseFixture database) : MaterialTestBase(database)
{
    private static readonly (HttpStatusCode, string) InUse = (HttpStatusCode.Conflict, "stock.serial_in_use");
    private static readonly (HttpStatusCode, string) WrongCode = (HttpStatusCode.Conflict, "stock.wrong_code");
    private static readonly (HttpStatusCode, string) Invalid = (HttpStatusCode.BadRequest, "validation.failed");

    [Fact]
    public async Task TheSameSerialIsNotUsedInTwoOpenWorks()
    {
        await PutOnShelfAsync(5);
        var first = await HoldForNewWorkAsync(1);
        var second = await HoldForNewWorkAsync(1);
        var issue = await TakeAsync(first, 1, serials: ["sn-1"]);

        Assert.Equal(InUse, (await TryTakeAsync(second, 1, serials: [" SN-1 "])).Refusal);
        Assert.Equal(4, await StockAsync());

        // The piece came back, so other work can have it.
        await SucceedAsync(GiveBackAsync(issue, 1, ["SN-1"]));
        await TakeAsync(second, 1, serials: ["SN-1"]);

        var history = ItemsOf(await Admin.ReadAsync($"stock/serials?partId={Part}&serial=sn-1"));
        Assert.Equal(2, history.Count);
        Assert.Equal(JsonValueKind.Null, history.Single(row => IdOf(row, "issueId") != issue).GetProperty("returnedAt").ValueKind);
        Assert.Equal(JsonValueKind.String, history.Single(row => IdOf(row, "issueId") == issue).GetProperty("returnedAt").ValueKind);
        Assert.Single(ItemsOf(await Admin.ReadAsync($"stock/serials?partId={Part}&isOut=true")));
    }

    [Fact]
    public async Task OfTwoIssuesAtTheSameMomentOneGetsTheSerial()
    {
        await PutOnShelfAsync(5);
        var first = await HoldForNewWorkAsync(1);
        var second = await HoldForNewWorkAsync(1);

        var answers = await Task.WhenAll(
            TryTakeAsync(first, 1, serials: ["SN-7"]), TryTakeAsync(second, 1, serials: ["SN-7"]));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(InUse, Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Equal(4, await StockAsync());
    }

    [Fact]
    public async Task OnlyTheCodeOfTheReservedPartTakesIt()
    {
        await PutOnShelfAsync(5);
        await AddPartAsync("OTHER-1");
        var held = await HoldForNewWorkAsync(2);

        Assert.Equal(WrongCode, (await TryTakeAsync(held, 1, code: "OTHER-1")).Refusal);
        var issue = await TakeAsync(held, 1, code: "flt-1");
        Assert.Equal(WrongCode, (await Admin.PostAsync(
            "stock/return", new { issueId = issue, binId = Shelf, quantity = 1, code = "OTHER-1" })).Refusal);

        Assert.Equal(4, await StockAsync());
    }

    [Fact]
    public async Task WorkThatAsksForSerialsTakesNoPieceWithoutOne()
    {
        await PutOnShelfAsync(5);
        var template = await AddTemplateAsync("Filter", new { parts = new[] { PartOf(Part, 2, serial: true) } });
        var held = await ReserveAsync(await AddWorkAsync(template), 2);

        Assert.Equal(Invalid, (await TryTakeAsync(held, 2)).Refusal);
        Assert.Equal(Invalid, (await TryTakeAsync(held, 2, serials: ["SN-1", "SN\0"])).Refusal);
        Assert.Equal(Invalid, (await TryTakeAsync(held, 2, serials: ["SN-1"])).Refusal);
        Assert.Equal(Invalid, (await TryTakeAsync(held, 2, serials: ["SN-1", "sn-1"])).Refusal);
        await TakeAsync(held, 2, serials: ["SN-1", "SN-2"]);

        Assert.Equal(3, await StockAsync());
    }

    [Fact]
    public async Task OnlyAPieceOfTheIssueComesBackAndOnlyOnce()
    {
        await PutOnShelfAsync(5);
        var issue = await TakeAsync(await HoldForNewWorkAsync(2), 2, serials: ["SN-1", "SN-2"]);
        var unknown = (HttpStatusCode.Conflict, "stock.serial_not_issued");

        Assert.Equal(Invalid, (await GiveBackAsync(issue, 1, null)).Refusal);
        Assert.Equal(unknown, (await GiveBackAsync(issue, 1, ["SN-3"])).Refusal);
        await SucceedAsync(GiveBackAsync(issue, 1, ["SN-1"]));
        Assert.Equal(unknown, (await GiveBackAsync(issue, 1, ["SN-1"])).Refusal);

        Assert.Equal(4, await StockAsync());
        Assert.Equal(3, await MovementsAsync());
    }

    [Fact]
    public async Task AScanThatIsSentTwiceMovesThePartOnce()
    {
        await PutOnShelfAsync(5);
        var held = await HoldForNewWorkAsync(2);
        var scan = new { reservationId = held, quantity = 1, code = "FLT-1", serials = new[] { "SN-1" } };

        await SucceedAsync(Admin.PostAsync("stock/issue", scan, "scan-1"));
        var again = await Admin.PostAsync("stock/issue", scan, "scan-1");

        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.Equal(4, await StockAsync());
        Assert.Equal(1, await CountAsync("serial_uses"));
    }

    /// <summary>Who may not hand the part out learns nothing about a serial number.</summary>
    [Fact]
    public async Task WithoutTheRightAUsedSerialAnswersLikeAFreeOne()
    {
        await PutOnShelfAsync(5);
        await TakeAsync(await HoldForNewWorkAsync(1), 1, serials: ["SN-1"]);
        var held = await HoldForNewWorkAsync(1);
        var site = await Admin.AddFacilityAsync("NORTH");
        var foreign = await SignInAsync("north", Role.Requester);
        await Organization.GrantAsync(foreign.Member, site, Role.StoreKeeper);

        foreach (var (person, expected) in new[]
        {
            (Technician, Forbidden),
            (foreign.Client, Invalid),
        })
        {
            var used = await TryTakeAsync(held, 1, serials: ["SN-1"], person: person);
            var free = await TryTakeAsync(held, 1, serials: ["SN-2"], person: person);
            Assert.Equal(expected, used.Refusal);
            Assert.Equal(WordsOf(free), WordsOf(used));
        }
    }

    /// <summary>The refusal says that the number is in use, and neither where nor for what.</summary>
    [Fact]
    public async Task ASerialInUseAtAnUnseenSiteIsRefusedWithoutDetails()
    {
        await PutOnShelfAsync(5);
        var held = await HoldForNewWorkAsync(1);
        var site = await Admin.AddFacilityAsync("NORTH");
        var store = (await SucceedAsync(
            Admin.PostAsync("warehouses", new { facilityId = site, code = "FAR", name = "Far store" }),
            HttpStatusCode.Created)).Id;
        var bin = (await SucceedAsync(
            Admin.PostAsync($"warehouses/{store}/bins", new { code = "N-1" }), HttpStatusCode.Created)).Id;
        await PutOnShelfAsync(1, bin: bin);
        var work = (await SucceedAsync(
            Admin.PostAsync("work-orders", new
            {
                facilityId = site,
                workTypeId = WorkType,
                priority = "Medium",
                title = "Far work",
                description = "At the other site.",
            }), HttpStatusCode.Created)).Id;
        var reservation = (await SucceedAsync(
            Admin.PostAsync("stock/reserve", new { workOrderId = work, partId = Part, binId = bin, quantity = 1 }),
            HttpStatusCode.Created)).Id;
        await TakeAsync(reservation, 1, serials: ["SN-1"]);
        var keeper = await SignInAsync("keeper", Role.StoreKeeper);

        var refused = await TryTakeAsync(held, 1, serials: ["SN-1"], person: keeper.Client);

        Assert.Equal(InUse, refused.Refusal);
        var text = refused.Body.GetRawText();
        foreach (var secret in new[] { $"{site}", $"{store}", $"{bin}", $"{work}", "NORTH", "FAR", "Far", "N-1" })
        {
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        }

        Assert.Empty(ItemsOf(await keeper.Client.ReadAsync($"stock/serials?partId={Part}&serial=SN-1")));
        await SucceedAsync(TryTakeAsync(held, 1, serials: ["SN-2"], person: keeper.Client));
    }

    /// <summary>The whole answer without the number of the request, which is always another one.</summary>
    private static string[] WordsOf(Answer answer) =>
    [
        .. answer.Body.EnumerateObject().Where(field => field.Name != "traceId")
            .Select(field => $"{field.Name}={field.Value.GetRawText()}"),
    ];

    private async Task<Guid> HoldForNewWorkAsync(decimal quantity) => await ReserveAsync(await AddWorkAsync(), quantity);

    private Task<Answer> TryTakeAsync(
        Guid reservation, decimal quantity, string? code = null, string[]? serials = null,
        OrganizationClient? person = null) =>
        (person ?? Admin).PostAsync("stock/issue", new { reservationId = reservation, quantity, code, serials });

    private async Task<Guid> TakeAsync(
        Guid reservation, decimal quantity, string? code = null, string[]? serials = null) =>
        IdOf((await SucceedAsync(TryTakeAsync(reservation, quantity, code, serials))).Body.GetProperty("movement"));

    private Task<Answer> GiveBackAsync(Guid issue, decimal quantity, string[]? serials) =>
        Admin.PostAsync("stock/return", new { issueId = issue, binId = Shelf, quantity, serials });
}
