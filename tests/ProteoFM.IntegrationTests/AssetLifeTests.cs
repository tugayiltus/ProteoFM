using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S4 (ADR-0068): the card of an asset holds its present state, and its events tell how it came there.</summary>
public sealed class AssetLifeTests(DatabaseFixture database) : CostTestBase(database)
{
    /// <summary>A day is written on the card or as an event. Either way the card and the history agree.</summary>
    [Fact]
    public async Task TheCardAndTheHistoryAgree()
    {
        var asset = await AddMachineAsync("AHU-2", new { installedOn = "2026-01-10" });

        await SucceedAsync(AddEventAsync(asset, "Installation", new { occurredOn = "2026-01-12" }), HttpStatusCode.Created);
        await SucceedAsync(
            AddEventAsync(asset, "Warranty", new { occurredOn = "2026-01-12", endsOn = "2028-01-11" }),
            HttpStatusCode.Created);

        var card = (await Admin.ReadAsync($"assets/{asset}")).ToString();
        Assert.Contains("\"installedOn\":\"2026-01-12\"", card, StringComparison.Ordinal);
        Assert.Contains("\"warrantyEndsOn\":\"2028-01-11\"", card, StringComparison.Ordinal);
        Assert.Equal(
            ["Installation 2026-01-10", "Installation 2026-01-12", "Warranty 2026-01-12"],
            (await EventsAsync(asset)).Select(row => $"{TextOf(row, "kind")} {TextOf(row, "occurredOn")}").Order());
    }

    [Fact]
    public async Task ChangingTheCardAddsAnEventOnlyForANewDay()
    {
        var asset = await AddMachineAsync("AHU-2", new { installedOn = "2026-01-10" });
        var card = await Admin.GetAsync($"assets/{asset}");
        var change = Join(
            new
            {
                code = "AHU-2",
                name = "Renamed",
                categoryId = card.Body.GetProperty("categoryId").GetGuid(),
                criticality = "Low",
                installedOn = "2026-01-10",
                version = card.Version,
            },
            null);
        await SucceedAsync(Admin.PutAsync($"assets/{asset}", change));
        Assert.Single(await EventsAsync(asset));

        (change["installedOn"], change["version"]) = ("2026-02-01", card.Version + 1);
        await SucceedAsync(Admin.PutAsync($"assets/{asset}", change));

        Assert.Equal(2, (await EventsAsync(asset)).Count);
    }

    [Fact]
    public async Task ARetiredAssetComesBackIntoUse()
    {
        var version = (await Admin.GetAsync($"assets/{Machine}")).Version;
        var retired = await SucceedAsync(Admin.PostAsync($"assets/{Machine}/deactivate", new { version }));

        var stale = await Admin.PostAsync($"assets/{Machine}/reactivate", new { version, reason = "Repaired" });
        var back = await SucceedAsync(
            Admin.PostAsync($"assets/{Machine}/reactivate", new { version = retired.Version, reason = "Repaired" }));

        Assert.Equal(Outdated, stale.Refusal);
        Assert.True(back.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal(["BackInUse", "Retirement"], (await EventsAsync(Machine)).Select(row => TextOf(row, "kind")!).Order());
    }

    /// <summary>An asset does not come back below one that is still retired.</summary>
    [Fact]
    public async Task AnAssetDoesNotComeBackToARetiredPlace()
    {
        var part = await AddMachineAsync("FAN-1", new { parentId = Machine });
        await UseAssetAsync(part, isActive: false);
        await UseAssetAsync(Machine, isActive: false);
        var body = new { version = (await Admin.GetAsync($"assets/{part}")).Version, reason = "Repaired" };

        Assert.Equal(Refused("asset.place_inactive"), (await Admin.PostAsync($"assets/{part}/reactivate", body)).Refusal);
        await UseAssetAsync(Machine, isActive: true);
        await SucceedAsync(Admin.PostAsync($"assets/{part}/reactivate", body));
    }

    [Fact]
    public async Task OnlyRealEventsAreEntered()
    {
        foreach (var kind in new[] { "Transfer", "Retirement", "BackInUse" })
        {
            Assert.Equal(["kind"], (await AddEventAsync(Machine, kind)).Fields);
        }

        Assert.Equal(["endsOn"], (await AddEventAsync(Machine, "Purchase", new { endsOn = "2030-01-01" })).Fields);
        Assert.Equal(["endsOn"], (await AddEventAsync(Machine, "Contract", new { endsOn = "2000-01-01" })).Fields);
        Assert.Equal(["currency"], (await AddEventAsync(Machine, "Purchase", new { amount = 5 })).Fields);
        Assert.Equal(["vendorId"], (await AddEventAsync(Machine, "Purchase", new { vendorId = Guid.NewGuid() })).Fields);
        Assert.Empty(await EventsAsync(Machine));
    }

    /// <summary>A technician reads the history without the price. The price is no cost line, because the order counts it.</summary>
    [Fact]
    public async Task ThePriceNeedsTheRightToSeeCost()
    {
        await SucceedAsync(
            AddEventAsync(Machine, "Purchase", new { amount = 9000, currency = Lira, reference = "INV-7" }),
            HttpStatusCode.Created);

        var seen = Assert.Single(ItemsOf(await Technician.ReadAsync($"assets/{Machine}/events")));

        Assert.Equal("INV-7", TextOf(seen, "reference"));
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("amount").ValueKind);
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("currency").ValueKind);
        Assert.Equal(9000, NumberOf(Assert.Single(await EventsAsync(Machine)), "amount"));
        Assert.True(await HasNoCostAsync(Admin));
        Assert.Equal(Forbidden, (await AddEventAsync(Machine, "Purchase", null, Technician)).Refusal);
    }

    [Fact]
    public async Task AnotherSiteDoesNotSeeTheHistory()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;

        Assert.Equal(NotFound, (await head.GetAsync($"assets/{Machine}/events")).Refusal);
        Assert.Equal(NotFound, (await AddEventAsync(Machine, "Purchase", null, head)).Refusal);
    }

    private async Task<Answer> AddEventAsync(Guid asset, string kind, object? more = null, OrganizationClient? person = null) =>
        await (person ?? Admin).PostAsync(
            $"assets/{asset}/events",
            Join(
                new { kind, occurredOn = "2026-01-05", version = (await Admin.GetAsync($"assets/{asset}")).Version }, more));

    private async Task<IReadOnlyList<JsonElement>> EventsAsync(Guid asset) =>
        ItemsOf(await Admin.ReadAsync($"assets/{asset}/events"));
}
