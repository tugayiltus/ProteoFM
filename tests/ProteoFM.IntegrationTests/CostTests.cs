using System.IO.Compression;
using System.Net;
using System.Text;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>S4 (ADR-0068): time, parts, outside service and further cost are each counted once, at the price of their day.</summary>
public sealed class CostTests(DatabaseFixture database) : CostTestBase(database)
{
    /// <summary>S4-T: two filters out, one back, 500 a piece, and two hours at 300 are 1,100.</summary>
    [Fact]
    public async Task TwoFiltersOneReturnedAndTwoHoursAreElevenHundred()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);

        var issue = await IssueAsync(work, 2);
        await ReturnAsync(issue, 1);
        await AddTimeAsync(work);

        Assert.Equal((600m, 500m, 0m, 0m, 1100m), await SumAsync(Admin, $"?workOrderId={work}"));
        Assert.Equal((600m, 500m, 0m, 0m, 1100m), await SumAsync(Admin, $"?assetId={Machine}"));
        Assert.Equal((600m, 500m, 0m, 0m, 1100m), await SumAsync(Admin, $"?departmentId={Department}"));
        var lines = ItemsOf(await Admin.ReadAsync($"{Costs}?workOrderId={work}"));
        Assert.Equal(3, lines.Count);
        Assert.Equal(
            [-500m, 600m, 1000m], lines.Select(line => NumberOf(line, "amount")).Order());
    }

    /// <summary>The time that was worked costs something, also when the person may not see the work any more.</summary>
    [Fact]
    public async Task TimeThatANewLimitEndsIsCounted()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        Api.Clock.Advance(TimeSpan.FromMinutes(30));

        await LimitAsync(Member, "calibration");

        Assert.Equal(150, (await SumAsync(Admin, $"?workOrderId={work}")).Labour);
    }

    /// <summary>S4-T: a later rate does not touch what is counted, whatever its first day is.</summary>
    [Fact]
    public async Task ANewRateNeverChangesCountedTime()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work);

        await AddRateAsync(900);
        await AddRateAsync(800, new { startsOn = Text(Today.AddDays(-3)) });
        Assert.Equal(600, (await SumAsync(Admin)).Total);

        await AddTimeAsync(work, 60);
        Assert.Equal(1400, (await SumAsync(Admin)).Total);
    }

    [Fact]
    public async Task TheRateOfThePersonComesBeforeTheRateOfTheSite()
    {
        await AddRateAsync(300);
        await AddRateAsync(450, new { facilityId = (Guid?)null, membershipId = Member });
        var work = await StartWorkAsync(Machine);

        await AddTimeAsync(work, 60);

        Assert.Equal(450, (await SumAsync(Admin)).Labour);
    }

    /// <summary>Time without a rate is named, not hidden, and the first rate that fits counts it once.</summary>
    [Fact]
    public async Task TimeWithoutARateWaitsForTheFirstOne()
    {
        var work = await StartWorkAsync(Machine);
        await AddTimeAsync(work);
        Assert.Equal(120, (await Admin.ReadAsync($"{Costs}/summary")).GetProperty("uncountedMinutes").GetInt32());

        await AddRateAsync(300, new { startsOn = Text(Today.AddDays(1)) });
        Assert.True(await HasNoCostAsync(Admin));
        await AddRateAsync(300);

        Assert.Equal(600, (await SumAsync(Admin)).Total);
        Assert.Equal(0, (await Admin.ReadAsync($"{Costs}/summary")).GetProperty("uncountedMinutes").GetInt32());
    }

    /// <summary>
    /// A planner takes the work away while the first rate is being stored. The timer that ends with it waits for that rate and
    /// is counted with it, not with the next one.
    /// </summary>
    [Fact]
    public async Task TimeThatEndsWhileARateIsAddedIsCountedWithIt()
    {
        var work = await StartWorkAsync(Machine);
        Api.Clock.Advance(TimeSpan.FromMinutes(20));
        var version = await VersionOfAsync("work_orders", work);
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand("LOCK TABLE org.cost_rates IN SHARE MODE", blocker);
        await hold.ExecuteNonQueryAsync(Token);

        // The rate has looked for open time and waits to be stored. The end of the timer waits for the rate.
        var rate = AddRateAsync(300);
        await WaitForAsync(blocker);
        var taken = Admin.PutAsync(
            $"work-orders/{work}/assignment", new { version, assigneeId = (Guid?)null, teamId = (Guid?)null });
        await WaitForAsync(blocker, 2);
        await transaction.CommitAsync(Token);
        await rate;
        await SucceedAsync(taken);

        Assert.Equal(100, (await SumAsync(Admin)).Labour);
        Assert.Equal(0, (await Admin.ReadAsync($"{Costs}/summary")).GetProperty("uncountedMinutes").GetInt32());
    }

    /// <summary>Lira and euro stay apart. No answer holds a sum over both.</summary>
    [Fact]
    public async Task CurrenciesAreNeverAddedUp()
    {
        await AddCostAsync(100);
        await AddCostAsync(40, new { currency = "EUR" });

        var totals = RowsOf(await Admin.ReadAsync($"{Costs}/summary"), "totals");

        Assert.Equal(
            [("EUR", 40m), (Lira, 100m)], totals.Select(row => (TextOf(row, "currency")!, NumberOf(row, "total"))));
    }

    /// <summary>The file holds the lines of the list beside it, and its second sheet names the currency.</summary>
    [Fact]
    public async Task TheFileKeepsToTheCurrencyOfTheList()
    {
        await AddCostAsync(100);
        await AddCostAsync(40, new { currency = "EUR" });

        Assert.Equal(["EUR"], await CurrenciesAsync("&currency=EUR"));
        Assert.Equal([Lira], await CurrenciesAsync($"&currency={Lira}"));
        Assert.Equal(["EUR", Lira], await CurrenciesAsync(""));
        // A currency that no line has gives an empty list, and so a file without lines.
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"{Costs}?currency=XXX")));
        Assert.Empty(await CurrenciesAsync("&currency=XXX"));

        using var book = new ZipArchive(new MemoryStream(
            await Admin.ReadBytesAsync($"{Costs}/export?format=Xlsx&language=en&currency=EUR")));
        using var filters = new StreamReader(book.GetEntry("xl/worksheets/sheet2.xml")!.Open());
        var described = await filters.ReadToEndAsync(Token);
        Assert.Contains("Currency", described, StringComparison.Ordinal);
        Assert.Contains("EUR", described, StringComparison.Ordinal);
    }

    /// <summary>A price that changes in the catalogue later does not reach the line of the movement.</summary>
    [Fact]
    public async Task APartKeepsThePriceOfItsMovement()
    {
        var work = await StartWorkAsync(Machine);
        var issue = await IssueAsync(work, 2);

        await Organization.ExecuteAsync("UPDATE org.parts SET unit_cost = 900 WHERE id = $1", Filter);
        await ReturnAsync(issue, 1);

        Assert.Equal(500, (await SumAsync(Admin)).Parts);
    }

    [Fact]
    public async Task TimeAndPartsCannotBeEnteredByHand()
    {
        foreach (var kind in new[] { "Labour", "Part" })
        {
            Assert.Equal(["kind"], (await TryCostAsync(100, new { kind })).Fields);
        }

        Assert.Equal(["amount"], (await TryCostAsync(0)).Fields);
        Assert.Equal(["amount"], (await TryCostAsync(1.005m)).Fields);
        Assert.Equal(["currency"], (await TryCostAsync(1, new { currency = "lira" })).Fields);
        Assert.Equal(["costOn"], (await TryCostAsync(1, new { costOn = Text(Today.AddDays(1)) })).Fields);
        Assert.Equal(["assetId"], (await TryCostAsync(1, new { assetId = Guid.NewGuid() })).Fields);
        Assert.True(await HasNoCostAsync(Admin));
    }

    /// <summary>One invoice of a vendor counts once. After its line was taken back, the right one can follow.</summary>
    [Fact]
    public async Task AJobOfAVendorIsPaidOnce()
    {
        var hired = await HireAsync("Alpha");
        var bill = new { kind = "OutsideService", workOrderId = hired.Work, vendorId = hired.Vendor, vendorJobId = hired.Job };
        var first = await AddCostAsync(700, bill);

        Assert.Equal(Refused("cost.already_counted"), (await TryCostAsync(700, bill)).Refusal);
        await SucceedAsync(Admin.PostAsync($"{Costs}/{first}/reverse", new { reason = "Wrong sum" }), HttpStatusCode.Created);
        await AddCostAsync(750, bill);

        Assert.Equal((0m, 0m, 750m, 0m, 750m), await SumAsync(Admin, $"?workOrderId={hired.Work}"));
    }

    /// <summary>
    /// The hours of outside people and the invoice for them are one expense, whichever comes first. Nobody gets an account.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OutsideHoursAndTheirInvoiceAreCountedOnce(bool isInvoiceNamed)
    {
        var hired = await HireAsync("Alpha");
        var people = await PeopleAsync();
        var hours = new
        {
            kind = "OutsideService",
            workOrderId = hired.Work,
            vendorId = hired.Vendor,
            vendorJobId = hired.Job,
            minutes = 90,
            hourlyRate = 300,
        };
        var bill = new
        {
            kind = "OutsideService",
            workOrderId = hired.Work,
            vendorId = hired.Vendor,
            vendorJobId = isInvoiceNamed ? hired.Job : (Guid?)null,
        };

        Assert.Equal(["amount"], (await TryCostAsync(500, hours)).Fields);
        Assert.Equal(
            ["minutes"], (await TryCostAsync(450, new { kind = "OutsideService", minutes = 90, hourlyRate = 300 })).Fields);
        var line = await AddCostAsync(450, hours);
        Assert.Equal(Refused("cost.already_counted"), (await TryCostAsync(450, bill)).Refusal);

        await SucceedAsync(Admin.PostAsync($"{Costs}/{line}/reverse", new { reason = "Invoice" }), HttpStatusCode.Created);
        await AddCostAsync(460, bill);
        Assert.Equal(Refused("cost.already_counted"), (await TryCostAsync(450, hours)).Refusal);

        Assert.Equal((0m, 0m, 460m, 0m, 460m), await SumAsync(Admin, $"?workOrderId={hired.Work}"));
        Assert.Equal(people, await PeopleAsync());
    }

    private async Task<long> PeopleAsync() => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM identity.memberships WHERE tenant_id = $1", Organization.Id))!;

    /// <summary>A wrong line is taken back by a second one. Counted lines follow only their own source.</summary>
    [Fact]
    public async Task ALineIsTakenBackOnceAndNeverChanged()
    {
        var work = await StartWorkAsync(Machine);
        await IssueAsync(work, 1);
        var part = ItemsOf(await Admin.ReadAsync(Costs)).Single().GetProperty("id").GetGuid();
        var line = await AddCostAsync(80);
        var reason = new { reason = "Typed twice" };

        var back = await SucceedAsync(Admin.PostAsync($"{Costs}/{line}/reverse", reason), HttpStatusCode.Created);

        Assert.Equal(-80, NumberOf(back.Body, "amount"));
        Assert.Equal(Refused("cost.already_reversed"), (await Admin.PostAsync($"{Costs}/{line}/reverse", reason)).Refusal);
        Assert.Equal(Refused("cost.not_reversible"), (await Admin.PostAsync($"{Costs}/{back.Id}/reverse", reason)).Refusal);
        Assert.Equal(Refused("cost.not_reversible"), (await Admin.PostAsync($"{Costs}/{part}/reverse", reason)).Refusal);
        Assert.Equal(500, (await SumAsync(Admin)).Total);
    }

    [Fact]
    public async Task ARepeatedRequestAddsOneLine()
    {
        var body = Join(
            new
            {
                facilityId = Organization.FacilityId,
                kind = "Other",
                costOn = Text(Today),
                amount = 10,
                currency = Lira,
                description = "Taxi",
            },
            null);
        var key = Guid.NewGuid().ToString();
        await SucceedAsync(Admin.PostAsync(Costs, body, key), HttpStatusCode.Created);

        Assert.Equal(Refused("idempotency.replayed"), (await Admin.PostAsync(Costs, body, key)).Refusal);
        Assert.Equal(10, (await SumAsync(Admin)).Total);
    }

    /// <summary>The first and the last day both count, in the time zone of the site.</summary>
    [Fact]
    public async Task APeriodHoldsItsWholeLastDayAtTheSite()
    {
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'Europe/Istanbul' WHERE id = $1", Organization.FacilityId);
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        var day = Today.AddDays(-5);

        // 21:30 UTC is half past midnight of the next day in Istanbul.
        await AddTimeAsync(work, 60, At(day, (22 * 60) + 30));

        Assert.True(await HasNoCostAsync(Admin, $"?from={Text(day)}&to={Text(day)}"));
        var next = Text(day.AddDays(1));
        Assert.Equal(300, (await SumAsync(Admin, $"?from={next}&to={next}")).Total);
        Assert.Equal(["to"], (await Admin.GetAsync($"{Costs}?from={next}&to={Text(day)}")).Fields);
    }

    /// <summary>The file holds the lines of the list, for the same person and the same filters.</summary>
    [Fact]
    public async Task TheFileHoldsTheLinesOfTheList()
    {
        await AddCostAsync(123.45m);
        await AddCostAsync(9, new { kind = "OutsideService", description = "Lift" });

        var text = Encoding.UTF8.GetString(
            await Admin.ReadBytesAsync($"{Costs}/export?format=Csv&language=en&kind=Other"));

        Assert.Contains("Crane", text, StringComparison.Ordinal);
        Assert.Contains("123.45", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Lift", text, StringComparison.Ordinal);
    }

    /// <summary>Rates of people and skills count everywhere, so only the whole organization sets them.</summary>
    [Fact]
    public async Task ARateHasOneOwnerAndNeedsTheRightThere()
    {
        var other = await Admin.AddFacilityAsync("NORTH");
        var head = await SignInAtAsync("head", Organization.FacilityId, Role.FacilityAdmin);

        Assert.Equal(["facilityId"], (await TryRateAsync(300, new { membershipId = Member })).Fields);
        Assert.Equal(["hourlyRate"], (await TryRateAsync(0)).Fields);
        Assert.Equal(HttpStatusCode.Created, (await TryRateAsync(300, null, head.Client)).Status);
        Assert.Equal(Forbidden, (await TryRateAsync(300, new { facilityId = other }, head.Client)).Refusal);
        Assert.Equal(
            Forbidden, (await TryRateAsync(300, new { facilityId = (Guid?)null, membershipId = Member }, head.Client)).Refusal);
        await AddRateAsync(500, new { facilityId = other });
        Assert.Single(ItemsOf(await head.Client.ReadAsync(Rates)));
        Assert.Equal(2, ItemsOf(await Admin.ReadAsync(Rates)).Count);
    }

    /// <summary>The last column of each line in the file.</summary>
    private async Task<IEnumerable<string>> CurrenciesAsync(string filter)
    {
        var file = Encoding.UTF8.GetString(await Admin.ReadBytesAsync($"{Costs}/export?format=Csv&language=en{filter}"));
        return file.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1)
            .Select(line => line[^Lira.Length..]).Order(StringComparer.Ordinal);
    }
}
