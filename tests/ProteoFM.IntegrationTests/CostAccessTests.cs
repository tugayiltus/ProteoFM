using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S4 (ADR-0068): who may see and write cost, and that no sum tells of hidden work.</summary>
public sealed class CostAccessTests(DatabaseFixture database) : CostTestBase(database)
{
    [Fact]
    public async Task ATechnicianSeesNoCost()
    {
        var work = await StartWorkAsync(Machine);
        await IssueAsync(work, 1);

        foreach (var path in new[] { Costs, $"{Costs}/summary", $"{Costs}/export?format=Csv", Budgets, Rates })
        {
            Assert.Equal(Forbidden, (await Technician.GetAsync(path)).Refusal);
        }

        Assert.Equal(Forbidden, (await TryCostAsync(1, null, Technician)).Refusal);
    }

    /// <summary>Whoever sees costs does not write them for that reason alone.</summary>
    [Fact]
    public async Task SeeingCostIsNotWritingIt()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        await AddCostAsync(20);

        Assert.Equal(20, (await SumAsync(planner)).Total);
        Assert.Equal(Forbidden, (await TryCostAsync(1, null, planner)).Refusal);
        Assert.Equal(Forbidden, (await planner.GetAsync(Rates)).Refusal);
    }

    [Fact]
    public async Task CostEndsAtTheOwnSite()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = (await SignInAtAsync("head", other, Role.FacilityAdmin)).Client;
        await AddCostAsync(20);
        await AddCostAsync(7, new { facilityId = other });

        Assert.Equal(7, (await SumAsync(head)).Total);
        Assert.True(await HasNoCostAsync(head, $"?facilityId={Organization.FacilityId}"));
        Assert.Equal(Forbidden, (await TryCostAsync(1, null, head)).Refusal);
    }

    /// <summary>
    /// Sensitive work is missing in lines, sums, budgets and files, and no number says that something is missing. Its own team
    /// still sees it.
    /// </summary>
    [Fact]
    public async Task NoSumTellsOfHiddenWork()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = (await SucceedAsync(
            Admin.PostAsync("request-categories", new { name = "Private", priority = "High" }), HttpStatusCode.Created)).Id;
        var secret = await StartWorkAsync(Machine, new { categoryId = category });
        await IssueAsync(secret, 1);
        await AddTimeAsync(secret);
        await SucceedAsync(
            Admin.PostAsync(Budgets, new
            {
                facilityId = Organization.FacilityId,
                departmentId = Department,
                startsOn = Text(Today.AddDays(-30)),
                endsOn = Text(Today.AddDays(30)),
                amount = 1000,
                currency = Lira,
            }),
            HttpStatusCode.Created);
        await SucceedAsync(MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member)));

        var hidden = await Admin.ReadAsync($"{Costs}/summary");
        Assert.True(await HasNoCostAsync(Admin));
        Assert.True(await HasNoCostAsync(Admin, $"?workOrderId={secret}"));
        Assert.Equal(0, hidden.GetProperty("uncountedMinutes").GetInt32());
        Assert.Equal(0, NumberOf(Assert.Single(ItemsOf(await Admin.ReadAsync(Budgets))), "actual"));
        Assert.Equal(["workOrderId"], (await TryCostAsync(1, new { workOrderId = secret })).Fields);

        Assert.Equal(500, (await SumAsync(handler.Client)).Total);
        Assert.Equal(
            120, (await handler.Client.ReadAsync($"{Costs}/summary")).GetProperty("uncountedMinutes").GetInt32());
        Assert.Equal(500, NumberOf(Assert.Single(ItemsOf(await handler.Client.ReadAsync(Budgets))), "actual"));
    }

    /// <summary>
    /// Minutes with an amount, or an hour with its price, tell what a colleague earns. Without the right to the rate, labour is one
    /// amount for the work: in the list, for the asset and in both files. The sums stay whole.
    /// </summary>
    [Fact]
    public async Task ACostReaderFindsNoRateOfAPerson()
    {
        await AddRateAsync(300);
        await AddRateAsync(451.25m, new { facilityId = (Guid?)null, membershipId = Member });
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work, 60);
        await AddTimeAsync(work, 60, Api.Clock.GetUtcNow().AddDays(-2));
        await IssueAsync(work, 1);
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var head = (await SignInAtAsync("head", Organization.FacilityId, Role.FacilityAdmin)).Client;

        foreach (var reader in new[] { planner, head })
        {
            foreach (var query in new[] { "", $"?assetId={Machine}", $"?workOrderId={work}", "?kind=Labour&pageSize=1" })
            {
                var page = await reader.ReadAsync($"{Costs}{query}");
                var labour = Assert.Single(ItemsOf(page), row => TextOf(row, "kind") == "Labour");
                Assert.Equal(902.5m, NumberOf(labour, "amount"));
                Assert.True(labour.GetProperty("isTotal").GetBoolean());
                Assert.Equal(JsonValueKind.Null, labour.GetProperty("minutes").ValueKind);
                Assert.Equal(JsonValueKind.Null, labour.GetProperty("unitPrice").ValueKind);
                Assert.DoesNotMatch("451[.,]25", page.ToString());
            }

            Assert.Equal(2, (await reader.ReadAsync(Costs)).GetProperty("total").GetInt32());
            Assert.Equal((902.5m, 500m, 0m, 0m, 1402.5m), await SumAsync(reader));
            Assert.DoesNotMatch("451[.,]25", (await reader.ReadAsync($"{Costs}/summary")).ToString());
            var csv = Encoding.UTF8.GetString(await reader.ReadBytesAsync($"{Costs}/export?format=Csv"));
            Assert.Matches("902[.,]5", csv);
            Assert.DoesNotMatch("451[.,]25", csv);
            using var book = new ZipArchive(new MemoryStream(await reader.ReadBytesAsync($"{Costs}/export?format=Xlsx")));
            using var sheet = new StreamReader(book.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            var cells = await sheet.ReadToEndAsync(Token);
            Assert.Matches("902[.,]5", cells);
            Assert.DoesNotMatch("451[.,]25", cells);
        }

        var lines = ItemsOf(await Admin.ReadAsync($"{Costs}?kind=Labour"));
        Assert.Equal([(60m, 451.25m), (60m, 451.25m)], lines.Select(row => (NumberOf(row, "minutes"), NumberOf(row, "unitPrice"))));
    }

    /// <summary>The rate of a site is open to whoever sets the rates of that site, and to nobody else there.</summary>
    [Fact]
    public async Task TheRateOfASiteIsForItsOwnManager()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work, 60);
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var head = (await SignInAtAsync("head", Organization.FacilityId, Role.FacilityAdmin)).Client;

        var open = Assert.Single(ItemsOf(await head.ReadAsync(Costs)));
        var closed = Assert.Single(ItemsOf(await planner.ReadAsync(Costs)));

        Assert.Equal((60m, 300m), (NumberOf(open, "minutes"), NumberOf(open, "unitPrice")));
        Assert.Equal(JsonValueKind.Null, closed.GetProperty("minutes").ValueKind);
        Assert.Equal(JsonValueKind.Null, closed.GetProperty("unitPrice").ValueKind);
    }

    /// <summary>A store keeper sees the cost of the site, but not which vendor it was paid to.</summary>
    [Fact]
    public async Task AVendorOfALineNeedsTheRightToSeeVendors()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var vendor = await AddVendorAsync("Alpha");
        var hidden = await AddVendorAsync("Beta", new { facilityIds = new[] { other } });
        await AddCostAsync(20, new { kind = "OutsideService", vendorId = vendor });
        var keeper = (await SignInAsync("keeper", Role.StoreKeeper)).Client;
        var head = (await SignInAtAsync("head", Organization.FacilityId, Role.FacilityAdmin)).Client;

        Assert.DoesNotContain("Alpha", (await keeper.ReadAsync(Costs)).ToString(), StringComparison.Ordinal);
        Assert.Equal("Alpha", TextOf(Assert.Single(ItemsOf(await head.ReadAsync(Costs))), "vendorName"));
        foreach (var vendorId in new[] { hidden, Guid.NewGuid() })
        {
            Assert.Equal(["vendorId"], (await TryCostAsync(1, new { kind = "OutsideService", vendorId }, head)).Fields);
        }
    }
}
