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

    /// <summary>A limit by type hides the cost of other work as well. What belongs to no work stays (ADR-0054).</summary>
    [Fact]
    public async Task ALimitByTypeHidesTheCostOfOtherWork()
    {
        var planner = await SignInAsync("limited", Role.Planner);
        var work = await StartWorkAsync(Machine);
        await IssueAsync(work, 1);
        await AddCostAsync(20, new { departmentId = Department });
        Assert.Equal(520, (await SumAsync(planner.Client)).Total);

        await LimitAsync(planner.Member, "calibration");

        Assert.Equal(20, (await SumAsync(planner.Client)).Total);
        Assert.Equal(20, (await SumAsync(planner.Client, $"?departmentId={Department}")).Total);
        Assert.True(await HasNoCostAsync(planner.Client, $"?workOrderId={work}"));
        Assert.DoesNotContain(
            work.ToString(), (await planner.Client.ReadAsync(Costs)).ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(520, (await SumAsync(Admin)).Total);
    }

    /// <summary>A person of a vendor is a member without a role, so nothing of money or of moves reaches them (ADR-0063).</summary>
    [Fact]
    public async Task APersonOfAVendorSeesNothingOfCostsAndMoves()
    {
        var hired = await HireAsync("Beta");
        await AddRateAsync(300);
        await AddCostAsync(20);

        foreach (var path in new[]
        {
            Costs, $"{Costs}/summary", $"{Costs}/export?format=Csv", $"{Costs}?workOrderId={hired.Work}", Budgets, Rates,
            "asset-transfers", $"assets/{Machine}/events",
        })
        {
            var answer = await hired.Client.GetAsync(path);
            Assert.Equal((path, HttpStatusCode.Forbidden), (path, answer.Status));
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await TryCostAsync(1, null, hired.Client)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await TryRateAsync(1, null, hired.Client)).Status);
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
    /// The minutes of everybody stand in the list of time, so any amount of labour tells what a colleague earns. Without the right to
    /// manage costs there is none in any form, and no sum from which it could be worked out.
    /// </summary>
    [Fact]
    public async Task ACostReaderFindsNoLabourInAnyForm()
    {
        await AddRateAsync(300);
        await AddRateAsync(451.25m, new { facilityId = (Guid?)null, membershipId = Member });
        await PlanAsync();
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work, 60);
        await IssueAsync(work, 1);
        var day = Text(Today);
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var head = (await SignInAtAsync("head", Organization.FacilityId, Role.FacilityAdmin)).Client;

        foreach (var reader in new[] { planner, head })
        {
            foreach (var query in new[] { "", $"?from={day}&to={day}", $"?workOrderId={work}", $"?assetId={Machine}" })
            {
                var page = await reader.ReadAsync($"{Costs}{query}");
                var line = Assert.Single(ItemsOf(page));
                Assert.Equal(("Part", 500m), (TextOf(line, "kind"), NumberOf(line, "amount")));
                Assert.Equal(1, page.GetProperty("total").GetInt32());
                Assert.True(page.GetProperty("isWithoutLabour").GetBoolean());

                var summary = await reader.ReadAsync($"{Costs}/summary{query}");
                var total = Assert.Single(RowsOf(summary, "totals"));
                Assert.Equal(JsonValueKind.Null, total.GetProperty("labour").ValueKind);
                Assert.Equal(500, NumberOf(total, "total"));
                Assert.True(summary.GetProperty("isWithoutLabour").GetBoolean());
            }

            Assert.True(await HasNoCostAsync(reader, "?kind=Labour"));
            Assert.True((await reader.ReadAsync($"{Costs}?kind=Labour")).GetProperty("isWithoutLabour").GetBoolean());
            Assert.False((await reader.ReadAsync($"{Costs}?kind=Part")).GetProperty("isWithoutLabour").GetBoolean());

            var budget = Assert.Single(ItemsOf(await reader.ReadAsync(Budgets)));
            Assert.Equal((1000m, 500m), (NumberOf(budget, "amount"), NumberOf(budget, "actual")));
            Assert.Equal(JsonValueKind.Null, budget.GetProperty("left").ValueKind);
            Assert.True(budget.GetProperty("isWithoutLabour").GetBoolean());

            var csv = Encoding.UTF8.GetString(await reader.ReadBytesAsync($"{Costs}/export?format=Csv&language=en"));
            var sheet = await SheetAsync(reader);
            foreach (var file in new[] { csv, sheet })
            {
                Assert.Contains("Amount without labour", file, StringComparison.Ordinal);
                Assert.DoesNotContain("Labour", file, StringComparison.Ordinal);
                Assert.DoesNotMatch("451[.,]25", file);
            }
        }

        Assert.Equal((451.25m, 500m, 0m, 0m, 951.25m), await SumAsync(Admin));
        var labour = Assert.Single(ItemsOf(await Admin.ReadAsync($"{Costs}?kind=Labour")));
        Assert.Equal((60m, 451.25m), (NumberOf(labour, "minutes"), NumberOf(labour, "unitPrice")));
        Assert.False((await Admin.ReadAsync($"{Costs}/summary")).GetProperty("isWithoutLabour").GetBoolean());
        var whole = Assert.Single(ItemsOf(await Admin.ReadAsync(Budgets)));
        Assert.Equal((951.25m, 48.75m), (NumberOf(whole, "actual"), NumberOf(whole, "left")));
        Assert.False(whole.GetProperty("isWithoutLabour").GetBoolean());
        Assert.DoesNotContain("without labour", await SheetAsync(Admin), StringComparison.Ordinal);
    }

    /// <summary>The manager of a site sees the labour that a rate of the site prices, because that rate is their own.</summary>
    [Fact]
    public async Task ARateOfTheOwnSiteShowsTheLabour()
    {
        await AddRateAsync(300);
        await PlanAsync();
        await AddTimeAsync(await StartWorkAsync(Machine), 60);
        var head = (await SignInAtAsync("head", Organization.FacilityId, Role.FacilityAdmin)).Client;

        var page = await head.ReadAsync($"{Costs}?kind=Labour");
        var budget = Assert.Single(ItemsOf(await head.ReadAsync(Budgets)));

        Assert.False(page.GetProperty("isWithoutLabour").GetBoolean());
        Assert.Equal((60m, 300m), (NumberOf(Assert.Single(ItemsOf(page)), "minutes"), NumberOf(ItemsOf(page)[0], "amount")));
        Assert.Equal((300m, 700m), (NumberOf(budget, "actual"), NumberOf(budget, "left")));
    }

    /// <summary>The right to manage costs at one site opens no labour that a rate of another site prices. One such line marks the sum.</summary>
    [Fact]
    public async Task OneLineThatIsLeftOutMarksTheSum()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work, 60);
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = await SignInAtAsync("head", other, Role.FacilityAdmin);
        await Organization.GrantAsync(head.Member, Organization.FacilityId, Role.Planner);
        await AddCostAsync(20, new { facilityId = other });

        var summary = await head.Client.ReadAsync($"{Costs}/summary");
        var own = await head.Client.ReadAsync($"{Costs}/summary?facilityId={other}");

        Assert.Equal(20, NumberOf(Assert.Single(RowsOf(summary, "totals")), "total"));
        Assert.True(summary.GetProperty("isWithoutLabour").GetBoolean());
        Assert.False(own.GetProperty("isWithoutLabour").GetBoolean());
    }

    private async Task PlanAsync() =>
        await SucceedAsync(
            Admin.PostAsync(Budgets, new
            {
                facilityId = Organization.FacilityId,
                departmentId = Department,
                startsOn = Text(Today.AddDays(-30)),
                endsOn = Text(Today),
                amount = 1000,
                currency = Lira,
            }),
            HttpStatusCode.Created);

    private static async Task<string> SheetAsync(OrganizationClient person)
    {
        using var book = new ZipArchive(
            new MemoryStream(await person.ReadBytesAsync($"{Costs}/export?format=Xlsx&language=en")));
        using var sheet = new StreamReader(book.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        return await sheet.ReadToEndAsync(Token);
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

    /// <summary>An own role reaches the costs of its sites, and the lines of work only with the right to see the work.</summary>
    [Fact]
    public async Task AnOwnRoleForCostsReachesItsSiteAndNoWork()
    {
        var other = await Admin.AddFacilityAsync("OTHER");
        var here = await SignInAsync("here", Role.Requester);
        var there = await SignInAsync("there", Role.Requester);
        await IssueAsync(await StartWorkAsync(Machine), 1);
        Assert.Single(ItemsOf(await Admin.ReadAsync(Costs)));
        Assert.Equal(Forbidden, (await here.Client.GetAsync(Costs)).Refusal);
        string[] permissions = ["ViewStockCosts", "ManageCosts"];
        var profile = (await SucceedAsync(
            Admin.PostAsync("role-profiles", new { name = "Costs", permissions }), HttpStatusCode.Created)).Id;
        await GiveAsync(here.Member, profile, Organization.FacilityId);
        await GiveAsync(there.Member, profile, other);

        Assert.Empty(ItemsOf(await here.Client.ReadAsync(Costs)));
        Assert.Equal(Forbidden, (await there.Client.PostAsync(Budgets, Budget())).Refusal);
        await SucceedAsync(here.Client.PostAsync(Budgets, Budget()), HttpStatusCode.Created);
        Assert.Empty(ItemsOf(await there.Client.ReadAsync(Budgets)));
    }

    private object Budget() => new
    {
        facilityId = Organization.FacilityId,
        departmentId = Department,
        startsOn = Text(Today.AddDays(-30)),
        endsOn = Text(Today.AddDays(30)),
        amount = 1000,
        currency = Lira,
    };

    private async Task GiveAsync(Guid member, Guid profileId, Guid facilityId) => await SucceedAsync(
        Admin.PutAsync($"members/{member}/role-profiles", new
        {
            version = await MemberVersionAsync(member),
            grants = new[] { new { profileId, facilityId } },
        }));
}
