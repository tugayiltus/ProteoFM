using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>S3-E and U20: offers and catalogues of the vendors, and their comparison for one part.</summary>
public sealed class PurchaseOfferTests(DatabaseFixture database) : PurchaseTestBase(database)
{
    private const string Header =
        "vendorExternalCode,vendorCode,sku,packSize,packPrice,currency,taxPercent,validFrom,validUntil";

    [Fact]
    public async Task PacksAndSinglesAreComparedByTheUnit()
    {
        var other = await AddSupplierAsync("Beta", "V-2");
        await AddOfferAsync(other, PriceOf(95, vendorCode: "B-1"));
        await AddOfferAsync(Supplier, PriceOf(900, packSize: 10, vendorCode: "A-10"));

        var compared = await CompareAsync(10);

        Assert.True(compared.GetProperty("isRanked").GetBoolean());
        Assert.Equal(
            [(1, "Alpha", 90m, 900m, 1080m), (2, "Beta", 95m, 950m, 1140m)],
            RowsOf(compared, "offers").Select(offer => (
                offer.GetProperty("rank").GetInt32(), TextOf(offer.GetProperty("vendor"), "name"),
                NumberOf(offer, "unitPrice"), NumberOf(offer, "net"), NumberOf(offer, "gross"))));

        // Four pieces still need a whole pack, and the comparison says so.
        var pack = Assert.Single(
            RowsOf(await CompareAsync(4), "offers"), offer => TextOf(offer, "vendorCode") == "A-10");
        Assert.Equal((1m, 10m, 900m), (NumberOf(pack, "packs"), NumberOf(pack, "orderedQuantity"), NumberOf(pack, "net")));
    }

    [Fact]
    public async Task AnExpiredOfferCannotBeChosen()
    {
        var expired = await AddOfferAsync(Supplier, PriceOf(1, vendorCode: "A-1"));
        await EndOfferAsync(expired);
        var valid = await AddOfferAsync(Supplier, PriceOf(5, vendorCode: "A-2"));

        var offers = RowsOf(await CompareAsync(1), "offers");

        Assert.Equal([null, "Expired"], offers.Select(offer => TextOf(offer, "obstacle")));
        Assert.Equal(1, offers[0].GetProperty("rank").GetInt32());
        Assert.Equal(JsonValueKind.Null, offers[1].GetProperty("rank").ValueKind);
        Assert.Equal((HttpStatusCode.Conflict, "purchase.offer_expired"), (await OrderByAsync(expired)).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await OrderByAsync(valid)).Status);
    }

    /// <summary>S3-E: there is no exchange rate, so nobody can say which of the two is cheaper.</summary>
    [Fact]
    public async Task DifferentCurrenciesAreNotRanked()
    {
        await AddOfferAsync(Supplier, PriceOf(900, packSize: 10, vendorCode: "A-10"));
        var dollars = await AddOfferAsync(Supplier, PriceOf(95, vendorCode: "A-1"), "USD");

        var compared = await CompareAsync(10);

        Assert.False(compared.GetProperty("isRanked").GetBoolean());
        Assert.Equal(2, RowsOf(compared, "offers").Count);
        Assert.All(
            RowsOf(compared, "offers"), offer => Assert.Equal(JsonValueKind.Null, offer.GetProperty("rank").ValueKind));
        Assert.Equal(["lines[0].quoteLineId"], (await OrderByAsync(dollars)).Fields);

        // An offer that nobody can choose does not stand in the way.
        await EndOfferAsync(dollars);
        Assert.True((await CompareAsync(10)).GetProperty("isRanked").GetBoolean());
    }

    /// <summary>The offers of one vendor cannot price an order at another one.</summary>
    [Fact]
    public async Task AnOfferBelongsToItsVendor()
    {
        var other = await AddSupplierAsync("Beta", "V-2");

        Assert.Equal(
            ["lines[0].quoteLineId"], (await OrderByAsync(await AddOfferAsync(other, PriceOf(95, vendorCode: "B-1")))).Fields);
    }

    /// <summary>U20: a new catalogue of a vendor takes the place of the last one. Typed offers and other vendors stay.</summary>
    [Fact]
    public async Task ACatalogueReplacesTheOneBefore()
    {
        await AddSupplierAsync("Beta", "V-2");
        var typed = await AddOfferAsync(Supplier, PriceOf(100, vendorCode: "A-9"));
        var files = new ImportClient(await Api.SignInAsync(Organization), Organization);
        await files.ImportAsync(
            "Offers", $"{Header}\n{Row("V-1", "A-10", "FLT-1", "10", "900")}\n{Row("V-2", "B-1", "FLT-1", "1", "95")}");

        await files.ImportAsync("Offers", $"{Header}\n{Row("V-1", "A-10", "FLT-1", "10", "800")}");

        var offers = RowsOf(await CompareAsync(10), "offers");
        Assert.Equal(
            [("A-10", 80m), ("B-1", 95m), ("A-9", 100m)],
            offers.Select(offer => (TextOf(offer, "vendorCode")!, NumberOf(offer, "unitPrice"))));
        var listed = ItemsOf(await Admin.ReadAsync($"supplier-offers?vendorId={Supplier}"));
        Assert.Equal(3, listed.Count);
        Assert.Equal(1, Assert.Single(listed, IsWithdrawn).GetProperty("catalogNumber").GetInt32());
        Assert.False(IsWithdrawn(Assert.Single(listed, row => IdOf(row) == IdOf(typed))));

        static bool IsWithdrawn(JsonElement row) => row.GetProperty("withdrawnAt").ValueKind != JsonValueKind.Null;
    }

    /// <summary>A file with a mistake is not applied, and each mistake stands at its row.</summary>
    [Fact]
    public async Task ACatalogueNamesItsMistakes()
    {
        var files = new ImportClient(await Api.SignInAsync(Organization), Organization);

        var preview = await files.PreviewAsync("Offers", string.Join('\n', Header,
            Row("V-9", "A-1", "FLT-1", "1", "5"), Row("V-1", "A-2", "NONE", "1", "5"),
            Row("V-1", "A-3", "FLT-1", "1", "cheap"), Row("V-1", "A-4", "FLT-1", "1", "5"),
            Row("V-1", "A-4", "FLT-1", "1", "6")));

        Assert.Equal(
            [
                (1, "vendorExternalCode", "import.vendor_missing"), (2, "sku", "import.part_missing"),
                (3, "packPrice", "import.wrong_number"), (5, "vendorCode", "import.duplicate"),
            ],
            ImportClient.IssuesOf(preview));
        Assert.Empty(RowsOf(await CompareAsync(1), "offers"));
    }

    private string Row(string vendor, string code, string sku, string packSize, string packPrice) =>
        $"{vendor},{code},{sku},{packSize},{packPrice},EUR,20,{Text(Today.AddDays(-1))},{Text(Today.AddDays(30))}";

    private Task<JsonElement> CompareAsync(int quantity) => Buyer.Client.ReadAsync(
        $"purchase-comparisons?facilityId={Organization.FacilityId}&partId={Part}&quantity={quantity}");

    private Task<Answer> OrderByAsync(JsonElement offer) =>
        AskForOrderAsync(Buyer.Client, new { partId = Part, quantity = 10, quoteLineId = QuoteOf(offer) });
}
