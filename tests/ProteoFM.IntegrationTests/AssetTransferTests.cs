using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S4 (ADR-0068): an asset changes its site only after two people, one for each site, accepted.</summary>
public sealed class AssetTransferTests(DatabaseFixture database) : CostTestBase(database)
{
    private const string Transfers = "asset-transfers";

    private Guid north;
    private OrganizationClient oldHead = null!;
    private OrganizationClient newHead = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        north = await Admin.AddFacilityAsync("NORTH");
        oldHead = (await SignInAtAsync("old", Organization.FacilityId, Role.FacilityAdmin)).Client;
        newHead = (await SignInAtAsync("new", north, Role.FacilityAdmin)).Client;
    }

    /// <summary>S4-T: without the acceptance of both sites nothing moves, in whichever order they answer.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NothingMovesBeforeBothSitesAccepted(bool newSiteFirst)
    {
        var transfer = await RequestAsync();
        Assert.Equal(Organization.FacilityId, await SiteOfAsync(Machine));

        await SucceedAsync(newSiteFirst ? AcceptNewAsync(transfer) : AcceptOldAsync(transfer));
        Assert.Equal(Organization.FacilityId, await SiteOfAsync(Machine));

        var done = await SucceedAsync(newSiteFirst ? AcceptOldAsync(transfer) : AcceptNewAsync(transfer));
        Assert.Equal("Completed", TextOf(done.Body, "status"));
        Assert.Equal(north, await SiteOfAsync(Machine));
        var step = Assert.Single(ItemsOf(await newHead.ReadAsync($"assets/{Machine}/events")));
        Assert.Equal(("Transfer", transfer), (TextOf(step, "kind"), step.GetProperty("transferId").GetGuid()));
        Assert.Equal(NotFound, (await oldHead.GetAsync($"assets/{Machine}/events")).Refusal);
        Assert.Equal(Refused("asset_transfer.closed"), (await AcceptOldAsync(transfer)).Refusal);
    }

    /// <summary>Whoever has the right at both sites still speaks for one of them only.</summary>
    [Fact]
    public async Task TwoDifferentPeopleAcceptEachAtTheirOwnSite()
    {
        var transfer = await RequestAsync();

        Assert.Equal(Forbidden, (await AcceptAsync(newHead, transfer, Organization.FacilityId)).Refusal);
        Assert.Equal(["facilityId"], (await AcceptAsync(Admin, transfer, Guid.NewGuid())).Fields);
        await SucceedAsync(AcceptAsync(Admin, transfer, Organization.FacilityId));
        Assert.Equal(Refused("asset_transfer.already_accepted"), (await AcceptOldAsync(transfer)).Refusal);
        Assert.Equal(Refused("asset_transfer.second_person"), (await AcceptAsync(Admin, transfer, north)).Refusal);

        Assert.Equal(Organization.FacilityId, await SiteOfAsync(Machine));
        await SucceedAsync(AcceptNewAsync(transfer));
        Assert.Equal(north, await SiteOfAsync(Machine));
    }

    /// <summary>
    /// S4-E: what was spent before the move stays with the old site. Open work stays there too, with its parts and its time, and
    /// can still be finished. New cost counts at the new site.
    /// </summary>
    [Fact]
    public async Task CostBeforeTheMoveStaysAtTheOldSite()
    {
        await AddRateAsync(300);
        await AddRateAsync(1000, new { facilityId = north });
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work, 60);
        var held = await SucceedAsync(
            Admin.PostAsync("stock/reserve", new { workOrderId = work, partId = Filter, binId = Shelf, quantity = 1 }),
            HttpStatusCode.Created);
        var transfer = await RequestAsync();
        Assert.Equal(1, (await oldHead.ReadAsync($"{Transfers}/{transfer}")).GetProperty("openWork").GetInt32());

        await SucceedAsync(AcceptOldAsync(transfer));
        await SucceedAsync(AcceptNewAsync(transfer));
        await SucceedAsync(Admin.PostAsync("stock/issue", new { reservationId = held.Id, quantity = 1 }));
        await AddTimeAsync(work, 60);
        await AddCostAsync(40, new { facilityId = north, assetId = Machine });

        Assert.Equal((600m, 500m, 0m, 0m, 1100m), await SumAsync(oldHead, $"?assetId={Machine}"));
        Assert.Equal((0m, 0m, 0m, 40m, 40m), await SumAsync(newHead, $"?assetId={Machine}"));
        Assert.Equal(1140, (await SumAsync(Admin, $"?assetId={Machine}")).Total);
        Assert.Equal(["assetId"], (await TryCostAsync(1, new { assetId = Machine })).Fields);
    }

    /// <summary>S4-E: with the same serial number at the new site a person chooses. Nothing is overwritten.</summary>
    [Theory]
    [InlineData("Keep", null, "SN-1")]
    [InlineData("Replace", "SN-2", "SN-2")]
    [InlineData("Clear", null, null)]
    public async Task APersonChoosesOnAClashOfTheSerialNumber(string serialChoice, string? newSerialNumber, string? result)
    {
        var asset = await AddMachineAsync("AHU-2", new { serialNumber = "SN-1" });
        var twin = await AddMachineAsync("AHU-3", new { serialNumber = "SN-1", facilityId = north });
        var transfer = await RequestAsync(asset);
        await SucceedAsync(AcceptOldAsync(transfer));

        Assert.Equal(Refused("asset_transfer.serial_clash"), (await AcceptNewAsync(transfer)).Refusal);
        Assert.Equal(
            Refused("asset_transfer.serial_clash"),
            (await AcceptNewAsync(transfer, new { serialChoice = "Replace", newSerialNumber = "SN-1" })).Refusal);
        Assert.Equal(["newSerialNumber"], (await AcceptNewAsync(transfer, new { serialChoice = "Replace" })).Fields);
        Assert.Equal(Organization.FacilityId, await SiteOfAsync(asset));
        await SucceedAsync(AcceptNewAsync(transfer, new { serialChoice, newSerialNumber }));

        Assert.Equal(result, await SerialOfAsync(asset));
        Assert.Equal("SN-1", await SerialOfAsync(twin));
    }

    /// <summary>
    /// The number was free when the new site accepted. When the old site accepts last, it is checked again, and the person who
    /// completes the move chooses. Before that the old site has no say in it.
    /// </summary>
    [Theory]
    [InlineData("Keep", null, "SN-1")]
    [InlineData("Replace", "SN-2", "SN-2")]
    [InlineData("Clear", null, null)]
    public async Task AClashThatCameAfterTheNewSiteAcceptedStopsTheMove(
        string serialChoice, string? newSerialNumber, string? result)
    {
        var asset = await AddMachineAsync("AHU-2", new { serialNumber = "SN-1" });
        var transfer = await RequestAsync(asset);
        var choice = new { serialChoice, newSerialNumber };
        Assert.Equal(["serialChoice"], (await AcceptOldAsync(transfer, choice)).Fields);
        await SucceedAsync(AcceptNewAsync(transfer));
        Assert.Equal(["serialChoice"], (await AcceptOldAsync(transfer, choice)).Fields);
        await AddMachineAsync("AHU-3", new { serialNumber = "SN-1", facilityId = north });

        Assert.Equal(Refused("asset_transfer.serial_clash"), (await AcceptOldAsync(transfer)).Refusal);
        Assert.Equal(
            Refused("asset_transfer.serial_clash"),
            (await AcceptOldAsync(transfer, new { serialChoice = "Replace", newSerialNumber = "SN-1" })).Refusal);
        Assert.Equal(Organization.FacilityId, await SiteOfAsync(asset));
        await SucceedAsync(AcceptOldAsync(transfer, choice));

        Assert.Equal(north, await SiteOfAsync(asset));
        Assert.Equal(result, await SerialOfAsync(asset));
    }

    /// <summary>A plan would send work to the wrong site by itself. The people end it, the move never does so silently.</summary>
    [Fact]
    public async Task ARunningPlanStopsTheMove()
    {
        var plan = await PlanAsync(Daily(), Machine);
        var transfer = await RequestAsync();
        await SucceedAsync(AcceptOldAsync(transfer));

        Assert.Equal(Refused("asset_transfer.still_running"), (await AcceptNewAsync(transfer)).Refusal);
        Assert.Equal(Organization.FacilityId, await SiteOfAsync(Machine));
        await SucceedAsync(StepAsync(plan, "suspend", "The machine moves."));
        await SucceedAsync(AcceptNewAsync(transfer));

        Assert.Equal(north, await SiteOfAsync(Machine));
    }

    [Fact]
    public async Task AnAssetWithPartsDoesNotMoveAlone()
    {
        var part = await AddMachineAsync("FAN-1", new { parentId = Machine });
        var whole = await RequestAsync();
        await SucceedAsync(AcceptOldAsync(whole));
        Assert.Equal(Refused("asset_transfer.has_parts"), (await AcceptNewAsync(whole)).Refusal);

        var transfer = await RequestAsync(part);
        await SucceedAsync(AcceptOldAsync(transfer));
        await SucceedAsync(AcceptNewAsync(transfer));

        Assert.Null(await Organization.ExecuteAsync("SELECT parent_id::text FROM org.assets WHERE id = $1", part) as string);
        await SucceedAsync(AcceptNewAsync(whole));
        Assert.Equal(north, await SiteOfAsync(Machine));
    }

    /// <summary>A link to a vendor that does not cover the new site ends, and the card of that vendor can still be saved.</summary>
    [Fact]
    public async Task OnlyAVendorOfTheNewSiteStaysLinked()
    {
        var linked = new { assetIds = new[] { Machine } };
        await AddVendorAsync("Here", linked);
        var both = await AddVendorAsync(
            "Both", new { linked.assetIds, facilityIds = new[] { Organization.FacilityId, north } });
        var transfer = await RequestAsync();
        await SucceedAsync(AcceptOldAsync(transfer));
        await SucceedAsync(AcceptNewAsync(transfer));

        Assert.Equal(both, await Organization.ExecuteAsync(
            "SELECT string_agg(vendor_id::text, ',')::uuid FROM org.vendor_assets WHERE asset_id = $1", Machine));
    }

    [Fact]
    public async Task EitherSiteRefusesAndOnlyTheOldOneCancels()
    {
        var body = new { reason = "No room", version = 1 };
        var first = await RequestAsync();
        Assert.Equal(Refused("asset_transfer.open"), (await TryRequestAsync(Machine)).Refusal);
        Assert.Equal(Forbidden, (await newHead.PostAsync($"{Transfers}/{first}/cancel", body)).Refusal);

        Assert.Equal("Refused", TextOf((await SucceedAsync(newHead.PostAsync($"{Transfers}/{first}/refuse", body))).Body, "status"));
        var second = await RequestAsync();
        await SucceedAsync(AcceptNewAsync(second));
        Assert.Equal(Outdated, (await oldHead.PostAsync($"{Transfers}/{second}/cancel", body)).Refusal);
        await SucceedAsync(oldHead.PostAsync($"{Transfers}/{second}/cancel", new { reason = "Not needed", version = 2 }));

        Assert.Equal(Refused("asset_transfer.closed"), (await AcceptOldAsync(second)).Refusal);
        Assert.Equal(Organization.FacilityId, await SiteOfAsync(Machine));
        Assert.Equal(2, ItemsOf(await newHead.ReadAsync(Transfers)).Count);
    }

    [Fact]
    public async Task OnlyTheTwoSitesTakePart()
    {
        var third = (await SignInAtAsync("third", await Admin.AddFacilityAsync("SOUTH"), Role.FacilityAdmin)).Client;
        var transfer = await RequestAsync();

        Assert.Empty(ItemsOf(await third.ReadAsync(Transfers)));
        Assert.Equal(NotFound, (await third.GetAsync($"{Transfers}/{transfer}")).Refusal);
        Assert.Equal(
            NotFound, (await third.PostAsync($"{Transfers}/{transfer}/refuse", new { reason = "No", version = 1 })).Refusal);
        Assert.Equal(["assetId"], (await TryRequestAsync(Pump, newHead)).Fields);
        Assert.Equal(Forbidden, (await TryRequestAsync(Pump, Technician)).Refusal);
        Assert.Equal(["toFacilityId"], (await Admin.PostAsync(
            Transfers, new { assetId = Pump, toFacilityId = Organization.FacilityId, reason = "Nowhere" })).Fields);
    }

    private Task<Answer> TryRequestAsync(Guid asset, OrganizationClient? person = null) =>
        (person ?? Admin).PostAsync(Transfers, new { assetId = asset, toFacilityId = north, reason = "The hall closes" });

    private async Task<Guid> RequestAsync(Guid? asset = null) =>
        (await SucceedAsync(TryRequestAsync(asset ?? Machine), HttpStatusCode.Created)).Id;

    private async Task<Answer> AcceptAsync(OrganizationClient person, Guid transfer, Guid facility, object? more = null) =>
        await person.PostAsync(
            $"{Transfers}/{transfer}/accept",
            Join(new { facilityId = facility, version = await VersionOfAsync("asset_transfers", transfer) }, more));

    private Task<Answer> AcceptOldAsync(Guid transfer, object? more = null) =>
        AcceptAsync(oldHead, transfer, Organization.FacilityId, more);

    private Task<Answer> AcceptNewAsync(Guid transfer, object? more = null) => AcceptAsync(newHead, transfer, north, more);

    private async Task<Guid> SiteOfAsync(Guid asset) =>
        (Guid)(await Organization.ExecuteAsync("SELECT facility_id FROM org.assets WHERE id = $1", asset))!;

    private async Task<string?> SerialOfAsync(Guid asset) =>
        await Organization.ExecuteAsync("SELECT serial_number FROM org.assets WHERE id = $1", asset) as string;
}
