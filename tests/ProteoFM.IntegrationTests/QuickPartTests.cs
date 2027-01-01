using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The catalogue that an outside system sends for a store, and the made up system that stands in for a real one.</summary>
public sealed class QuickPartTests(DatabaseFixture database) : IntegrationTestBase(database)
{
    private const string QuickParts = "quick-parts";
    private const string Reviews = "integrations/sku-reviews";

    private string Records => Path.Combine(TemporaryFolder, "records.jsonl");

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>(base.Settings)
    {
        ["Integrations:FakeErpFile"] = Records,
    };

    /// <summary>A09-T: two gaskets that differ in one millimeter reach the supplier under their own numbers.</summary>
    [Fact]
    public async Task AnOrderNamesTheRightOneOfTwoSimilarGaskets()
    {
        var connection = await ConnectWithGasketsAsync();

        var byCode = await OrderAsync(connection, "PO-1", new { quantity = 2, code = "M-41" });
        var bySku = await OrderAsync(connection, "PO-2", new { quantity = 2, sku = "GSK-40", price = PriceOf(3) });
        var mixedUp = await OrderAsync(connection, "PO-3", new { quantity = 2, code = "M-41", sku = "GSK-40" });
        var unknown = await OrderAsync(connection, "PO-4", new { quantity = 2, code = "M-42" });

        Assert.Equal(("GSK-41", "M-41"), await OnlyLineAsync(byCode));
        Assert.Equal(("GSK-40", "M-40"), await OnlyLineAsync(bySku));
        Assert.Contains("order.lines[0].sku", mixedUp.GetProperty("errorFields").ToString(), StringComparison.Ordinal);
        Assert.Contains("order.lines[0].code", unknown.GetProperty("errorFields").ToString(), StringComparison.Ordinal);
        Assert.Equal(2, await CountAsync("purchase_orders"));
    }

    [Fact]
    public async Task TheListShowsMakerVariantAndFittingAssetsButNoPrice()
    {
        await ConnectWithGasketsAsync();
        var part = ItemsOf(await Admin.ReadAsync($"{QuickParts}?search=M-40"))[0];
        var asset = await AddAssetAsync("PUMP-1");
        await SucceedAsync(Admin.PostAsync($"parts/{IdOf(part, "partId")}/assets", new { assetId = asset }));

        var row = Assert.Single(ItemsOf(await Admin.ReadAsync($"{QuickParts}?assetId={asset}&warehouseId={Store}")));

        Assert.Equal(
            ("erp", "GSK-40", "MK-40", "40 mm", "Unknown"),
            (TextOf(row, "sourceSystem"), TextOf(row, "sku"), TextOf(row, "makerCode"), TextOf(row, "variant"),
                TextOf(row, "stockState")));
        Assert.Equal("PUMP-1", TextOf(Assert.Single(RowsOf(row, "assets")), "code"));
        Assert.DoesNotContain("price", row.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A09-T: the stock of the other system is information with a time, and nothing here reserves it.</summary>
    [Fact]
    public async Task AnOldStockFigureIsShownAsOldAndReservesNothing()
    {
        var connection = await ConnectWithGasketsAsync();
        var now = Api.Clock.GetUtcNow();
        await ApplyAsync(connection, StockOf("ST-1", 1, now, ("M-40", 12), ("M-99", 3)));
        await ApplyAsync(connection, StockOf("ST-2", 1, now.AddHours(-1), ("M-40", 50)));

        var fresh = await QuickPartAsync("M-40");
        Assert.Equal((12m, "Fresh"), (NumberOf(fresh, "stockQuantity"), TextOf(fresh, "stockState")));
        Assert.Equal("UnknownCode", TextOf(await ReviewAsync("M-99"), "reason"));

        // A new catalogue keeps the figure and its time.
        await ApplyAsync(connection, CatalogOf(2, Gaskets));
        await ApplyAsync(connection, OrderWith("PO-1", new { quantity = 2, code = "M-40" }));
        Api.Clock.Advance(TimeSpan.FromHours(25));
        var admin = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        var old = Assert.Single(ItemsOf(await admin.ReadAsync($"{QuickParts}?search=M-40")));

        Assert.Equal((12m, "Old"), (NumberOf(old, "stockQuantity"), TextOf(old, "stockState")));
        Assert.Equal(0, await CountAsync("stock_reservations"));
        Assert.Equal(0, await CountAsync("stock_balances"));
    }

    [Fact]
    public async Task ACountFromTheFutureIsNotTaken()
    {
        var connection = await ConnectWithGasketsAsync();

        var answer = await SucceedAsync(SendEventAsync(
            connection, StockOf("ST-1", 1, Api.Clock.GetUtcNow().AddHours(1), ("M-40", 12))));

        Assert.Equal("Failed", TextOf(answer.Body, "state"));
        Assert.Equal("Unknown", TextOf(await QuickPartAsync("M-40"), "stockState"));
    }

    [Fact]
    public async Task AWrongNumberWaitsForAPersonAndLeavesTheOthersAlone()
    {
        var connection = await ConnectWithGasketsAsync();
        object[] items =
        [
            ItemOf("M-40", "GSK-40"), ItemOf("M-41", "GSK-41"), ItemOf("M-42", "GSK-4O"),
            ItemOf("M-50", "FLT-1"), ItemOf("M-51", "FLT-1"),
        ];

        await ApplyAsync(connection, CatalogOf(2, items));

        Assert.Equal(["M-40", "M-41"], await CodesAsync(Admin));
        Assert.Equal("DuplicateSku", TextOf(await ReviewAsync("M-50"), "reason"));
        Assert.Equal("DuplicateSku", TextOf(await ReviewAsync("M-51"), "reason"));
        var wrong = await ReviewAsync("M-42");
        Assert.Equal(("UnknownSku", "Open"), (TextOf(wrong, "reason"), TextOf(wrong, "state")));

        var part = await AddPartAsync("GSK-42");
        var decision = new { version = wrong.GetProperty("version").GetInt32(), partId = part };
        var path = $"{Reviews}/{IdOf(wrong)}";
        Assert.Equal(Forbidden, (await Buyer.Client.PostAsync($"{path}/map", decision)).Refusal);
        Assert.Equal(HttpStatusCode.NotFound, (await (await StrangerAsync()).PostAsync($"{path}/map", decision)).Status);
        await SucceedAsync(Admin.PostAsync($"{path}/map", decision));
        Assert.Equal(Outdated, (await Admin.PostAsync($"{path}/dismiss", new { decision.version })).Refusal);
        await ApplyAsync(connection, CatalogOf(3, items));

        Assert.Equal(["M-40", "M-41", "M-42"], await CodesAsync(Admin));
        Assert.Equal(part, IdOf(await QuickPartAsync("M-42"), "partId"));
        Assert.Equal("Mapped", TextOf(await ReviewAsync("M-42"), "state"));
    }

    /// <summary>One review opens with the rights of the list, and says after a decision of somebody else what holds now.</summary>
    [Fact]
    public async Task OneReviewOpensWithTheRightsOfTheList()
    {
        var connection = await ConnectAsync();
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "NONE")));
        var listed = await ReviewAsync("M-1");
        var path = $"{Reviews}/{IdOf(listed)}";

        Assert.Equal(listed.ToString(), (await Admin.ReadAsync(path)).ToString());
        Assert.Equal(Forbidden, (await Buyer.Client.GetAsync(path)).Refusal);
        Assert.Equal(HttpStatusCode.NotFound, (await (await StrangerAsync()).GetAsync(path)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Reviews}/{Guid.NewGuid()}")).Status);

        var version = listed.GetProperty("version").GetInt32();
        await SucceedAsync(Admin.PostAsync($"{path}/dismiss", new { version }));
        Assert.Equal(Outdated, (await Admin.PostAsync($"{path}/dismiss", new { version })).Refusal);
        var current = await Admin.ReadAsync(path);
        Assert.Equal(("Dismissed", version + 1), (TextOf(current, "state"), current.GetProperty("version").GetInt32()));
    }

    [Fact]
    public async Task ADismissedCodeStaysDismissed()
    {
        var connection = await ConnectAsync();
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "NONE")));
        var review = await ReviewAsync("M-1");

        await SucceedAsync(Admin.PostAsync(
            $"{Reviews}/{IdOf(review)}/dismiss", new { version = review.GetProperty("version").GetInt32() }));
        await ApplyAsync(connection, CatalogOf(2, ItemOf("M-1", "NONE")));

        Assert.Equal("Dismissed", TextOf(await ReviewAsync("M-1"), "state"));
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"{Reviews}?state=Open")));
    }

    [Fact]
    public async Task ADismissedCodeWithAValidNumberWaitsForAPerson()
    {
        var connection = await ConnectAsync();
        var part = await AddPartAsync("GSK-40");
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "NONE")));
        await DecideAsync(await ReviewAsync("M-1"), "dismiss");

        // The other code has the same number of ours. The dismissed one does not make it a double.
        await ApplyAsync(connection, CatalogOf(2, ItemOf("M-1", "GSK-40"), ItemOf("M-2", "GSK-40")));

        Assert.Equal(["M-2"], await CodesAsync(Admin));
        Assert.Equal(1, await CountAsync("quote_lines"));
        Assert.Equal("Dismissed", TextOf(await ReviewAsync("M-1"), "state"));

        await DecideAsync(await ReviewAsync("M-1"), "map", part);
        await ApplyAsync(connection, CatalogOf(3, ItemOf("M-1", "GSK-40")));

        Assert.Equal(["M-1"], await CodesAsync(Admin));
    }

    [Fact]
    public async Task TheSameCodeOfTwoSuppliersMeansTwoParts()
    {
        await AddSupplierAsync("Beta", "V-2");
        var first = await AddPartAsync("GSK-40");
        var second = await AddPartAsync("GSK-41");
        var connection = await ConnectAsync();
        var site = Organization.FacilityId;
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "NONE")));
        await ApplyAsync(connection, CatalogOf(1, site, "V-2", ItemOf("M-1", "NONE")));
        var reviews = ItemsOf(await Admin.ReadAsync(Reviews));
        Assert.Equal(["Alpha", "Beta"], reviews.Select(row => TextOf(row, "vendorName")).Order(StringComparer.Ordinal));

        await DecideAsync(reviews.Single(row => IdOf(row, "vendorId") == Supplier), "map", first);
        await ApplyAsync(connection, CatalogOf(2, ItemOf("M-1", "NONE")));
        await ApplyAsync(connection, CatalogOf(2, site, "V-2", ItemOf("M-1", "NONE")));

        Assert.Equal(first, IdOf(await QuickPartAsync("M-1"), "partId"));

        // A report of stock names no supplier. With two parts behind the code it counts for neither, until a person decides.
        await ApplyAsync(connection, CatalogOf(3, site, "V-2", ItemOf("M-1", "GSK-41")));
        await ApplyAsync(connection, StockOf("ST-1", 1, Api.Clock.GetUtcNow(), ("M-1", 7)));
        Assert.All(ItemsOf(await Admin.ReadAsync(QuickParts)), row => Assert.Equal("Unknown", TextOf(row, "stockState")));
        var unclear = Assert.Single(
            ItemsOf(await Admin.ReadAsync(Reviews)), row => TextOf(row, "reason") == "AmbiguousCode");
        Assert.Equal(JsonValueKind.Null, unclear.GetProperty("vendorId").ValueKind);

        await DecideAsync(unclear, "map", second);
        await ApplyAsync(connection, StockOf("ST-1", 2, Api.Clock.GetUtcNow(), ("M-1", 7)));

        var counted = Assert.Single(
            ItemsOf(await Admin.ReadAsync(QuickParts)), row => TextOf(row, "stockState") == "Fresh");
        Assert.Equal(second, IdOf(counted, "partId"));
    }

    [Fact]
    public async Task AMappedCodeWithTheNumberOfAnotherPartWaitsForAPerson()
    {
        var part = await AddPartAsync("GSK-40");
        await AddPartAsync("GSK-41");
        var connection = await ConnectAsync();
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "NONE")));
        await DecideAsync(await ReviewAsync("M-1"), "map", part);
        await ApplyAsync(connection, CatalogOf(2, ItemOf("M-1", "NONE")));
        Assert.Equal(["M-1"], await CodesAsync(Admin));

        await ApplyAsync(connection, CatalogOf(3, ItemOf("M-1", "GSK-41")));

        Assert.Empty(await CodesAsync(Admin));
        var review = await ReviewAsync("M-1");
        Assert.Equal(("OtherSku", "Open", "GSK-41"), (
            TextOf(review, "reason"), TextOf(review, "state"), TextOf(review, "sku")));

        // The person stays with the part and has seen the number, so it does not come back a second time.
        await DecideAsync(review, "map", part);
        await ApplyAsync(connection, CatalogOf(4, ItemOf("M-1", "GSK-41")));

        Assert.Equal(part, IdOf(await QuickPartAsync("M-1"), "partId"));
    }

    [Fact]
    public async Task OnlyTheNumberThatAPersonSawIsConfirmed()
    {
        var part = await AddPartAsync("GSK-40");
        await AddPartAsync("GSK-41");
        await AddPartAsync("GSK-42");
        var connection = await ConnectAsync();
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "NONE")));
        await DecideAsync(await ReviewAsync("M-1"), "map", part);

        await ApplyAsync(connection, CatalogOf(2, ItemOf("M-1", "GSK-41")));
        await ApplyAsync(connection, CatalogOf(3, ItemOf("M-1", "GSK-40")));
        Assert.Equal("Mapped", TextOf(await ReviewAsync("M-1"), "state"));
        var offers = await CountAsync("supplier_offers");

        // That the right number came in between says nothing about the other one.
        await ApplyAsync(connection, CatalogOf(4, ItemOf("M-1", "GSK-41")));

        Assert.Empty(await CodesAsync(Admin));
        Assert.Equal(offers, await CountAsync("supplier_offers"));
        var seen = await ReviewAsync("M-1");
        Assert.Equal(("OtherSku", "Open"), (TextOf(seen, "reason"), TextOf(seen, "state")));

        await DecideAsync(seen, "map", part);
        await ApplyAsync(connection, CatalogOf(5, ItemOf("M-1", "GSK-41")));
        Assert.Equal(part, IdOf(await QuickPartAsync("M-1"), "partId"));

        await ApplyAsync(connection, CatalogOf(6, ItemOf("M-1", "GSK-42")));
        Assert.Empty(await CodesAsync(Admin));
        Assert.Equal(("GSK-42", "Open"), (
            TextOf(await ReviewAsync("M-1"), "sku"), TextOf(await ReviewAsync("M-1"), "state")));
    }

    [Fact]
    public async Task ANumberThatChangedAfterThePageWasOpenedIsNotConfirmed()
    {
        var part = await AddPartAsync("GSK-40");
        await AddPartAsync("GSK-41");
        var connection = await ConnectAsync();
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "NONE")));
        var opened = await ReviewAsync("M-1");
        await ApplyAsync(connection, CatalogOf(2, ItemOf("M-1", "OTHER")));

        var refused = await Admin.PostAsync(
            $"{Reviews}/{IdOf(opened)}/map", new { version = opened.GetProperty("version").GetInt32(), partId = part });

        Assert.Equal(Outdated, refused.Refusal);
        Assert.Equal("Open", TextOf(await ReviewAsync("M-1"), "state"));
    }

    [Fact]
    public async Task ACatalogueNeedsAConnectionForEverySiteOfTheSupplier()
    {
        await AddPartAsync("GSK-40");
        var home = Organization.FacilityId;
        var south = await Admin.AddFacilityAsync("SOUTH");
        await AddVendorAsync("Beta", new { kind = "Supplier", externalCode = "V-2", facilityIds = new[] { home, south } });
        var local = await ConnectAsync("local");
        var item = ItemOf("M-1", "GSK-40");

        var refused = (await SucceedAsync(SendEventAsync(
            local, CatalogOf(1, home, "V-2", item, ItemOf("M-2", "NONE"))))).Body;

        Assert.Equal(("Failed", "integration.supplier_sites"), (TextOf(refused, "state"), TextOf(refused, "error")));
        Assert.DoesNotContain("SOUTH", refused.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(south.ToString(), refused.ToString(), StringComparison.OrdinalIgnoreCase);
        foreach (var table in new[] { "supplier_catalog_versions", "supplier_offers", "quote_lines", "quick_parts", "sku_reviews" })
        {
            Assert.Equal(0, await CountAsync(table));
        }

        await ApplyAsync(local, CatalogOf(1, item));
        await ApplyAsync(await ConnectAsync("wide", null, home, south), CatalogOf(1, home, "V-2", item));
        Assert.Equal(2, await CountAsync("quick_parts"));
    }

    /// <summary>The sites of a connection never change, so the entry is repeated with the one that replaced it.</summary>
    [Fact]
    public async Task ARefusedCatalogueIsAppliedOnceAWiderConnectionIsOpen()
    {
        var (entry, sites) = await RefusedCatalogueAsync();
        await ConnectAsync("local", ["SendParts"], sites);

        var applied = await RepeatAsync(entry);

        Assert.Equal("Applied", TextOf(applied, "state"));
        Assert.Equal(["M-1"], await CodesAsync(Admin));
    }

    [Theory]
    [InlineData("other-system", "SendParts", true, false)]
    [InlineData("local", "SendOrders", true, false)]
    [InlineData("local", "SendParts", false, false)]
    [InlineData("local", "SendParts", true, true)]
    public async Task ARepeatBorrowsNoRightFromAnUnfitConnection(string source, string scope, bool isWide, bool isRevoked)
    {
        var (entry, sites) = await RefusedCatalogueAsync();
        var replacement = await ConnectAsync(source, [scope], isWide ? sites : sites[1..]);
        if (isRevoked)
        {
            await RevokeAsync(replacement);
        }

        var refused = await RepeatAsync(entry);

        Assert.Equal(("Failed", "integration.supplier_sites"), (TextOf(refused, "state"), TextOf(refused, "error")));
        Assert.Equal(0, await CountAsync("quick_parts"));
    }

    [Fact]
    public async Task AConnectionOfAnotherOrganizationHelpsNoRepeat()
    {
        var (entry, _) = await RefusedCatalogueAsync();
        var (stranger, other) = await StrangerWithSiteAsync();
        await SucceedAsync(
            stranger.PostAsync(Connectors, ConnectorOf("local", EveryScope, other.FacilityId)), HttpStatusCode.Created);

        Assert.Equal("Failed", TextOf(await RepeatAsync(entry), "state"));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"{Inbox}/{entry}/replay", new { version = 1 })).Status);
    }

    [Fact]
    public async Task ASettledCodeThatLeavesTheCatalogueWaitsForAPersonAgain()
    {
        var connection = await ConnectWithGasketsAsync();
        await AddPartAsync("GSK-99");
        await ApplyAsync(connection, StockOf("ST-1", 1, Api.Clock.GetUtcNow(), ("M-99", 5)));
        Assert.Equal("Open", TextOf(await ReviewAsync("M-99"), "state"));
        await ApplyAsync(connection, CatalogOf(2, [.. Gaskets, ItemOf("M-99", "GSK-99")]));
        await ApplyAsync(connection, StockOf("ST-1", 2, Api.Clock.GetUtcNow(), ("M-99", 5)));
        Assert.Equal("Resolved", TextOf(await ReviewAsync("M-99"), "state"));

        await ApplyAsync(connection, CatalogOf(3, Gaskets));
        await ApplyAsync(connection, StockOf("ST-1", 3, Api.Clock.GetUtcNow(), ("M-99", 5)));

        var review = await ReviewAsync("M-99");
        Assert.Equal(("UnknownCode", "Open"), (TextOf(review, "reason"), TextOf(review, "state")));
    }

    /// <summary>The review of the supplier is settled too, so nobody would hear of the code.</summary>
    [Fact]
    public async Task ACodeWhoseSupplierReviewIsSettledWaitsForAPersonWhenItLeavesTheCatalogue()
    {
        var connection = await ConnectWithGasketsAsync();
        await ApplyAsync(connection, CatalogOf(2, [.. Gaskets, ItemOf("M-99", "GSK-99")]));
        await AddPartAsync("GSK-99");
        await ApplyAsync(connection, CatalogOf(3, [.. Gaskets, ItemOf("M-99", "GSK-99")]));
        Assert.Equal("Resolved", TextOf(await ReviewAsync("M-99"), "state"));

        await ApplyAsync(connection, CatalogOf(4, Gaskets));
        await ApplyAsync(connection, StockOf("ST-1", 1, Api.Clock.GetUtcNow(), ("M-99", 5)));

        var open = Assert.Single(ItemsOf(await Admin.ReadAsync($"{Reviews}?state=Open")));
        Assert.Equal(("M-99", "UnknownCode"), (TextOf(open, "outsideCode"), TextOf(open, "reason")));
    }

    [Fact]
    public async Task AMappedCodeWhosePartLeavesTheCatalogueWaitsForAPersonUntilItIsBack()
    {
        await AddSupplierAsync("Beta", "V-2");
        await AddPartAsync("GSK-40");
        var second = await AddPartAsync("GSK-41");
        var connection = await ConnectAsync();
        var site = Organization.FacilityId;
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "GSK-40")));
        await ApplyAsync(connection, CatalogOf(1, site, "V-2", ItemOf("M-1", "GSK-41")));
        await ApplyAsync(connection, StockOf("ST-1", 1, Api.Clock.GetUtcNow(), ("M-1", 7)));
        await DecideAsync(await ReviewAsync("M-1"), "map", second);

        await ApplyAsync(connection, CatalogOf(2, site, "V-2", ItemOf("M-2", "FLT-1")));
        await ApplyAsync(connection, StockOf("ST-1", 2, Api.Clock.GetUtcNow(), ("M-1", 7)));

        // The code now stands for the other part only, but the person said something else.
        var review = await ReviewAsync("M-1");
        Assert.Equal(("UnknownCode", "Open"), (TextOf(review, "reason"), TextOf(review, "state")));
        Assert.DoesNotContain(ItemsOf(await Admin.ReadAsync(QuickParts)), row => TextOf(row, "stockState") == "Fresh");

        await ApplyAsync(connection, CatalogOf(3, site, "V-2", ItemOf("M-1", "GSK-41")));
        await ApplyAsync(connection, StockOf("ST-1", 3, Api.Clock.GetUtcNow(), ("M-1", 7)));

        Assert.Equal("Mapped", TextOf(await ReviewAsync("M-1"), "state"));
        var counted = Assert.Single(
            ItemsOf(await Admin.ReadAsync(QuickParts)), row => TextOf(row, "stockState") == "Fresh");
        Assert.Equal(second, IdOf(counted, "partId"));
    }

    [Fact]
    public async Task MoreKnownEntriesThanTheAnswerHoldsAreNotMissing()
    {
        const int Entries = 502;
        var connection = await ConnectAsync();
        await SucceedAsync(SendEventAsync(connection, OrderEvent("PO-1")));
        await Organization.ExecuteAsync(
            "INSERT INTO org.inbox_events SELECT (jsonb_populate_record(entry, "
            + "jsonb_build_object('id', gen_random_uuid(), 'external_key', 'PO-' || number))).* "
            + "FROM org.inbox_events entry, generate_series(2, $2) number WHERE entry.tenant_id = $1",
            Organization.Id, Entries);
        Assert.Equal(Entries, await CountAsync("inbox_events"));
        await WriteAsync(
            [.. Enumerable.Range(1, Entries + 1).Select(number => RecordOf("erp", OrderEvent($"PO-{number}")))]);

        var answer = await Admin.ReadAsync($"{Connectors}/{connection.Id}/differences?kind=Order");

        var difference = Assert.Single(RowsOf(answer, "differences"));
        Assert.Equal(($"PO-{Entries + 1}", "Missing"), (TextOf(difference, "key"), TextOf(difference, "kind")));
    }

    /// <summary>A supplier always has its sites. One without any is unknown everywhere, also to a connection for all sites.</summary>
    [Fact]
    public async Task ACatalogueOfASupplierWithoutSitesIsRefused()
    {
        await AddPartAsync("GSK-40");
        var connection = await ConnectAsync();
        await Organization.ExecuteAsync("DELETE FROM org.vendor_sites WHERE vendor_id = $1", Supplier);

        var refused = (await SucceedAsync(SendEventAsync(connection, CatalogOf(1, ItemOf("M-1", "GSK-40"))))).Body;

        Assert.Equal("Failed", TextOf(refused, "state"));
        Assert.Contains("catalog.supplierCode", refused.GetProperty("errorFields").ToString(), StringComparison.Ordinal);
        Assert.Equal(0, await CountAsync("quick_parts"));
    }

    [Fact]
    public async Task ANewCatalogueWithdrawsOnlyItsOwnPrices()
    {
        await AddOfferAsync(Supplier, PriceOf(9, vendorCode: "BY-HAND"));
        var connection = await ConnectWithGasketsAsync();

        await ApplyAsync(connection, CatalogOf(2, ItemOf("M-40", "GSK-40")));

        Assert.Equal(["M-40"], await CodesAsync(Admin));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.supplier_offers WHERE tenant_id = $1 AND withdrawn_at IS NOT NULL", Organization.Id));
        Assert.Equal(3, await CountAsync("supplier_offers"));
    }

    [Fact]
    public async Task ACodeThatStandsTwiceInACatalogueIsRefusedAsAWhole()
    {
        var connection = await ConnectWithGasketsAsync();

        var answer = await SucceedAsync(SendEventAsync(
            connection, CatalogOf(2, ItemOf("M-40", "GSK-40"), ItemOf("M-40", "GSK-41"))));

        Assert.Equal("Failed", TextOf(answer.Body, "state"));
        Assert.Equal(["M-40", "M-41"], await CodesAsync(Admin));
    }

    [Fact]
    public async Task ACatalogueBelongsToOneSiteAndOneOrganization()
    {
        var south = await Admin.AddFacilityAsync("SOUTH");
        await SucceedAsync(
            Admin.PostAsync("warehouses", new { facilityId = south, code = "MAIN", name = "South store" }),
            HttpStatusCode.Created);
        await AddVendorAsync("Beta", new { kind = "Supplier", externalCode = "V-2", facilityIds = new[] { south } });
        await AddPartAsync("GSK-40");
        await AddPartAsync("GSK-41");
        var connection = await ConnectAsync("erp", null, Organization.FacilityId, south);
        await ApplyAsync(connection, CatalogOf(1, ItemOf("M-1", "GSK-40")));
        await ApplyAsync(connection, CatalogOf(1, south, "V-2", ItemOf("M-1", "GSK-41")));
        var local = await SignInAsync("local", Role.Requester);
        Assert.Equal(Forbidden, (await local.Client.GetAsync(QuickParts)).Refusal);
        await Organization.GrantAsync(local.Member, south, Role.StoreKeeper);

        var seen = Assert.Single(ItemsOf(await local.Client.ReadAsync(QuickParts)));

        Assert.Equal(("GSK-41", south), (TextOf(seen, "sku"), IdOf(seen, "facilityId")));
        Assert.Equal(2, ItemsOf(await Admin.ReadAsync(QuickParts)).Count);
        Assert.Empty(ItemsOf(await (await StrangerAsync()).ReadAsync(QuickParts)));
    }

    [Fact]
    public async Task AKeyWithoutTheRightForPartsSendsNoCatalogue()
    {
        var connection = await ConnectAsync(scopes: ["SendOrders"]);

        Assert.Equal(MissingScope, (await SendEventAsync(connection, CatalogOf(1, Gaskets))).Refusal);
        Assert.Equal(MissingScope, (await SendEventAsync(
            connection, StockOf("ST-1", 1, Api.Clock.GetUtcNow(), ("M-40", 1)))).Refusal);
    }

    /// <summary>I1-E: a run that breaks in the middle keeps what came, and the next one makes nothing twice.</summary>
    [Fact]
    public async Task ARunThatBreaksInTheMiddleIsRepeatedWithoutCopies()
    {
        var connection = await ConnectAsync();
        var orders = Enumerable.Range(1, 4).Select(number => RecordOf("erp", OrderEvent($"PO-{number}"))).ToArray();
        await WriteAsync(orders[0], orders[1], orders[2][..40]);

        var broken = await SyncAsync(connection);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, "integration.source_failed"), broken.Refusal);
        Assert.Equal(2, await CountAsync("purchase_orders"));
        await WriteAsync([.. orders, RecordOf("other", OrderEvent("PO-9"))]);
        var differences = await Admin.ReadAsync($"{Connectors}/{connection.Id}/differences?kind=Order");
        Assert.Equal(["PO-3", "PO-4"], RowsOf(differences, "differences").Select(row => TextOf(row, "key")));

        var repaired = await SucceedAsync(SyncAsync(connection));
        var again = await SucceedAsync(SyncAsync(connection));

        Assert.Equal((2, 2), (repaired.Body.GetProperty("applied").GetInt32(), repaired.Body.GetProperty("repeated").GetInt32()));
        Assert.Equal((0, 4), (again.Body.GetProperty("applied").GetInt32(), again.Body.GetProperty("repeated").GetInt32()));
        Assert.Equal(4, await CountAsync("purchase_orders"));
        Assert.Empty(RowsOf(await Admin.ReadAsync($"{Connectors}/{connection.Id}/differences?kind=Order"), "differences"));
    }

    [Fact]
    public async Task ARunTakesOnlyWhatTheConnectionMaySend()
    {
        var connection = await ConnectAsync(scopes: ["SendParts"]);
        await WriteAsync(
            RecordOf("erp", OrderEvent("PO-1")), RecordOf("erp", CatalogOf(1, ItemOf("M-1", "FLT-1"))));

        var answer = await SucceedAsync(SyncAsync(connection));

        Assert.Equal((1, 1), (answer.Body.GetProperty("applied").GetInt32(), answer.Body.GetProperty("skipped").GetInt32()));
        Assert.Equal(0, await CountAsync("purchase_orders"));
        Assert.Equal(Forbidden, (await SyncAsync(connection, Buyer.Client)).Refusal);
        Assert.Equal(HttpStatusCode.NotFound, (await SyncAsync(connection, await StrangerAsync())).Status);
        await RevokeAsync(connection);
        Assert.Equal((HttpStatusCode.Conflict, "integration.revoked"), (await SyncAsync(connection)).Refusal);
    }

    private static object[] Gaskets => [ItemOf("M-40", "GSK-40", "40 mm"), ItemOf("M-41", "GSK-41", "41 mm")];

    private async Task<Connection> ConnectWithGasketsAsync()
    {
        await AddPartAsync("GSK-40");
        await AddPartAsync("GSK-41");
        var connection = await ConnectAsync();
        await ApplyAsync(connection, CatalogOf(1, Gaskets));
        return connection;
    }

    private static object ItemOf(string code, string sku, string? variant = null) => new
    {
        code,
        sku,
        price = PriceOf(3),
        makerCode = $"MK-{code[2..]}",
        variant,
    };

    private object CatalogOf(long version, params object[] items) =>
        CatalogOf(version, Organization.FacilityId, "V-1", items);

    private object CatalogOf(long version, Guid site, string supplier, params object[] items) => new
    {
        kind = "Catalog",
        key = $"CAT-{supplier}",
        version,
        facilityId = site,
        catalog = new
        {
            warehouseCode = "MAIN",
            supplierCode = supplier,
            currency = "EUR",
            validFrom = Text(Today.AddDays(-1)),
            validUntil = Text(Today.AddDays(30)),
            items,
        },
    };

    private object StockOf(string key, long version, DateTimeOffset at, params (string Code, decimal Quantity)[] items) => new
    {
        kind = "Stock",
        key,
        version,
        facilityId = Organization.FacilityId,
        stock = new { warehouseCode = "MAIN", at, items = items.Select(item => new { code = item.Code, quantity = item.Quantity }) },
    };

    private object OrderWith(string key, object line) => new
    {
        kind = "Order",
        key,
        version = 1,
        facilityId = Organization.FacilityId,
        order = new
        {
            supplierCode = "V-1",
            warehouseCode = "MAIN",
            currency = "EUR",
            deliveryAddress = "Gate 2",
            invoiceAddress = "Office 1",
            lines = new[] { line },
        },
    };

    /// <summary>The connection that sent the catalogue has one of the two sites of the supplier and is revoked.</summary>
    private async Task<(Guid Entry, Guid[] Sites)> RefusedCatalogueAsync()
    {
        await AddPartAsync("GSK-40");
        Guid[] sites = [Organization.FacilityId, await Admin.AddFacilityAsync("SOUTH")];
        await AddVendorAsync("Beta", new { kind = "Supplier", externalCode = "V-2", facilityIds = sites });
        var narrow = await ConnectAsync("local");
        var refused = (await SucceedAsync(SendEventAsync(
            narrow, CatalogOf(1, sites[0], "V-2", ItemOf("M-1", "GSK-40"))))).Body;
        Assert.Equal("integration.supplier_sites", TextOf(refused, "error"));
        await RevokeAsync(narrow);
        return (IdOf(refused), sites);
    }

    private async Task<JsonElement> RepeatAsync(Guid entry)
    {
        var version = await VersionOfAsync("inbox_events", entry);
        return (await SucceedAsync(Admin.PostAsync($"{Inbox}/{entry}/replay", new { version }))).Body;
    }

    private async Task ApplyAsync(Connection connection, object entry)
    {
        var answer = await SucceedAsync(SendEventAsync(connection, entry));
        Assert.True(TextOf(answer.Body, "state") == "Applied", answer.Body.ToString());
    }

    private async Task<JsonElement> OrderAsync(Connection connection, string key, object line) =>
        (await SucceedAsync(SendEventAsync(connection, OrderWith(key, line)))).Body;

    private async Task<(string?, string?)> OnlyLineAsync(JsonElement answer)
    {
        Assert.True(TextOf(answer, "state") == "Applied", answer.ToString());
        var read = await ReadOrderAsync(IdOf(answer, "purchaseOrderId"));
        var line = Assert.Single(RowsOf(RowsOf(read, "versions")[0], "lines"));
        return (TextOf(line, "sku"), TextOf(line.GetProperty("price"), "vendorCode"));
    }

    private async Task<JsonElement> QuickPartAsync(string code) =>
        Assert.Single(ItemsOf(await Admin.ReadAsync($"{QuickParts}?search={code}")));

    private async Task<JsonElement> ReviewAsync(string code) =>
        Assert.Single(ItemsOf(await Admin.ReadAsync(Reviews)), row => TextOf(row, "outsideCode") == code);

    private Task<Answer> DecideAsync(JsonElement review, string step, Guid? partId = null)
    {
        var version = review.GetProperty("version").GetInt32();
        return SucceedAsync(Admin.PostAsync(
            $"{Reviews}/{IdOf(review)}/{step}", partId is null ? new { version } : new { version, partId }));
    }

    private static async Task<string?[]> CodesAsync(OrganizationClient person) =>
        [.. ItemsOf(await person.ReadAsync(QuickParts)).Select(row => TextOf(row, "outsideCode")).Order(StringComparer.Ordinal)];

    private Task<Answer> SyncAsync(Connection connection, OrganizationClient? person = null) =>
        (person ?? Admin).PostAsync($"{Connectors}/{connection.Id}/sync", new { });

    private static string RecordOf(string sourceSystem, object entry) =>
        JsonSerializer.Serialize(new Dictionary<string, object> { ["sourceSystem"] = sourceSystem, ["event"] = entry });

    private Task WriteAsync(params string[] lines) =>
        File.WriteAllLinesAsync(Records, lines, TestContext.Current.CancellationToken);

    private async Task<Guid> AddAssetAsync(string code)
    {
        var category = await SucceedAsync(
            Admin.PostAsync("asset-categories", new { code = "PMP", name = "Pumps" }), HttpStatusCode.Created);
        return (await SucceedAsync(
            Admin.PostAsync("assets", new
            {
                code,
                name = "Pump",
                categoryId = category.Id,
                facilityId = Organization.FacilityId,
                criticality = "Low",
            }),
            HttpStatusCode.Created)).Id;
    }
}
