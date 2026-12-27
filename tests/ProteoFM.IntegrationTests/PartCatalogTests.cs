using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class PartCatalogTests(DatabaseFixture database) : StockTestBase(database)
{
    private static readonly string[] AllFields =
        ["sku", "name", "minimumStock", "maximumStock", "leadTimeDays", "currency", "properties"];

    [Fact]
    public async Task TwoPartsThatLookAlikeCanBeToldApart()
    {
        var left = await AddPartAsync("PMP-100-L", new
        {
            name = "Pump seal",
            supplierCode = "S-900",
            supplierName = "Seals and more",
            properties = new[] { new { name = "Diameter", value = "40 mm" } },
        });
        var right = await AddPartAsync("PMP-100-R", new
        {
            name = "Pump seal",
            supplierCode = "S-901",
            supplierName = "Seals and more",
            properties = new[] { new { name = "Diameter", value = "42 mm" } },
        });
        var linked = await Admin.PostAsync(
            $"parts/{left}/equivalents", new { equivalentId = right, reason = "Fits with the wide ring." });

        Assert.Equal(HttpStatusCode.OK, linked.Status);
        var rows = ItemsOf(await Admin.ReadAsync("parts?search=pump"));
        Assert.Equal(["PMP-100-L", "PMP-100-R"], rows.Select(row => TextOf(row, "sku")));
        Assert.Equal(
            ["40 mm", "42 mm"], rows.Select(row => TextOf(row.GetProperty("properties")[0], "value")));
        Assert.Equal(["S-900", "S-901"], rows.Select(row => TextOf(row, "supplierCode")));
        var equivalent = Assert.Single(linked.Body.GetProperty("equivalents").EnumerateArray());
        Assert.Equal(("PMP-100-R", "Fits with the wide ring."), (TextOf(equivalent, "sku"), TextOf(equivalent, "reason")));
        Assert.Empty((await Admin.ReadAsync($"parts/{right}")).GetProperty("equivalents").EnumerateArray());
    }

    /// <summary>
    /// The first request waits for the part with the smaller identifier. The other part is still free then, so it does not
    /// hold what the second request needs.
    /// </summary>
    [Fact]
    public async Task TwoPartsCanStandInForEachOtherAtTheSameMoment()
    {
        var parts = new[] { await AddPartAsync("L-1"), await AddPartAsync("R-1") };
        var (first, second) = (parts.Min(), parts.Max());

        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.parts WHERE id = $1 FOR UPDATE", first);
        var backward = LinkAsync(second, first);
        await held.WaitForBlockedRequestAsync();
        var forward = LinkAsync(first, second);
        await held.ChangeWhenBlockedAsync("SELECT 1 FROM org.parts WHERE id = $1 FOR UPDATE NOWAIT", second);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), ((await backward).Status, (await forward).Status));

        Task<Answer> LinkAsync(Guid part, Guid equivalentId) => Admin.PostAsync(
            $"parts/{part}/equivalents", new { equivalentId, reason = "Fits as well." });
    }

    [Fact]
    public async Task APartIsFoundByEachOfItsNames()
    {
        await AddPartAsync("FLT-1", new
        {
            name = "Air filter",
            category = "Ventilation",
            barcode = "4006381333931",
            supplierCode = "AF77",
            supplierName = "Clean Air",
        });
        await AddPartAsync("LMP-1", new { name = "Lamp", category = "Light" });

        foreach (var search in new[] { "flt-1", "air FIL", "ventil", "4006381", "af77", "clean" })
        {
            Assert.Equal(["FLT-1"], await SkusAsync(Admin, $"?search={Uri.EscapeDataString(search)}"));
        }

        Assert.Equal(["LMP-1"], await SkusAsync(Admin, "?category=Light"));
        Assert.Equal(["FLT-1"], await SkusAsync(Admin, "?supplier=Clean%20Air"));
        Assert.Empty(await SkusAsync(Admin, "?search=100%25"));
    }

    [Fact]
    public async Task ACodeIsUniqueWithoutCapitals()
    {
        await AddPartAsync("ABC-1", new { barcode = "777" });

        var sku = await Admin.PostAsync("parts", PartOf("abc-1"));
        var barcode = await Admin.PostAsync("parts", PartOf("ABC-2", new { barcode = "777" }));

        Assert.Equal((HttpStatusCode.Conflict, "part.code_taken"), sku.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "part.code_taken"), barcode.Refusal);
    }

    [Fact]
    public async Task ARepeatedRequestMakesOnePart()
    {
        var key = Guid.NewGuid().ToString();
        var first = await Admin.PostAsync("parts", PartOf("ONE"), key);
        var second = await Admin.PostAsync("parts", PartOf("ONE"), key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), second.Refusal);
        Assert.Equal(["ONE"], await SkusAsync(Admin));
    }

    [Fact]
    public async Task WrongValuesAreNamed()
    {
        var answer = await Admin.PostAsync("parts", PartOf(" ", new
        {
            name = "",
            minimumStock = 1.5,
            reorderPoint = 5,
            leadTimeDays = -1,
            unitCost = 12.5,
            properties = new[] { new { name = "Size", value = "1" }, new { name = "size", value = "2" } },
        }));

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), answer.Refusal);
        Assert.Equal(AllFields.Order(), answer.Fields.Order());
    }

    [Fact]
    public async Task AFractionNeedsAUnitThatAllowsIt()
    {
        var piece = await Admin.PostAsync("parts", PartOf("P", new { minimumStock = 0.5 }));
        var meter = await Admin.PostAsync("parts", PartOf("M", new { unit = "Meter", minimumStock = 0.125 }));

        Assert.Equal(["minimumStock"], piece.Fields);
        Assert.Equal(HttpStatusCode.Created, meter.Status);
        Assert.True(meter.Body.GetProperty("part").GetProperty("allowsFractions").GetBoolean());
    }

    [Fact]
    public async Task AChangeNeedsTheNewestVersion()
    {
        var part = await AddPartAsync("V-1");
        var body = PartOf("V-1", new { name = "New name", isActive = false, version = 1 });

        var changed = await Admin.PutAsync($"parts/{part}", body);
        var late = await Admin.PutAsync($"parts/{part}", body);

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal("New name", TextOf(changed.Body.GetProperty("part"), "name"));
        Assert.Equal(Outdated, late.Refusal);
        Assert.Equal(["V-1"], await SkusAsync(Admin, "?isActive=false"));
        Assert.Empty(await SkusAsync(Admin, "?isActive=true"));
    }

    [Fact]
    public async Task AScannedCodeFindsTheBarcodeFirst()
    {
        await AddPartAsync("A-1", new { barcode = "B-1" });
        await AddPartAsync("B-1");

        Assert.Equal("A-1", TextOf(await Admin.ReadAsync("parts/lookup?code=B-1"), "sku"));
        Assert.Equal("A-1", TextOf(await Admin.ReadAsync("parts/lookup?code=%20a-1"), "sku"));
        Assert.Equal(NotFound, (await Admin.GetAsync("parts/lookup?code=none")).Refusal);
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync("parts/lookup")).Status);
    }

    [Fact]
    public async Task PartsAreCountedByCategoryAndSupplier()
    {
        await AddPartAsync("G-1", new { category = "Light", supplierName = "Lux" });
        await AddPartAsync("G-2", new { category = "Light" });
        await AddPartAsync("G-3");

        Assert.Equal([("Light", 2), (null, 1)], await GroupsAsync("Category"));
        Assert.Equal([("Lux", 1), (null, 2)], await GroupsAsync("Supplier"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync("parts/groups?by=9")).Status);
    }

    [Fact]
    public async Task AnAssetShowsItsPartsAndAPartItsAssets()
    {
        var asset = await AddAssetAsync("A-7");
        var part = await AddPartAsync("BELT");
        await AddPartAsync("OTHER");

        var linked = await Admin.PostAsync($"parts/{part}/assets", new { assetId = asset });
        var twice = await Admin.PostAsync($"parts/{part}/assets", new { assetId = asset });

        Assert.Equal("A-7", TextOf(Assert.Single(linked.Body.GetProperty("assets").EnumerateArray()), "code"));
        Assert.Equal((HttpStatusCode.Conflict, "part.link_exists"), twice.Refusal);
        Assert.Equal(["BELT"], await SkusAsync(Admin, $"?assetId={asset}"));

        var removed = await Admin.DeleteAsync($"parts/{part}/assets/{asset}");
        Assert.Empty(removed.Body.GetProperty("assets").EnumerateArray());
        Assert.Equal(NotFound, (await Admin.DeleteAsync($"parts/{part}/assets/{asset}")).Refusal);
    }

    [Fact]
    public async Task OnlyTheAdministratorOfTheOrganizationWritesTheCatalogue()
    {
        var part = await AddPartAsync("R-1", new { unitCost = 12.5, currency = "EUR" });
        foreach (var (role, sees, costs) in new[]
        {
            (Role.Planner, true, true), (Role.Technician, true, false), (Role.StoreKeeper, true, true),
            (Role.Requester, false, false),
        })
        {
            var person = await SignInAsync(role.ToString().ToUpperInvariant(), role);
            var read = await person.Client.GetAsync($"parts/{part}");
            Assert.Equal(sees ? HttpStatusCode.OK : HttpStatusCode.Forbidden, read.Status);
            if (sees)
            {
                var cost = read.Body.GetProperty("part").GetProperty("unitCost");
                Assert.Equal(costs ? JsonValueKind.Number : JsonValueKind.Null, cost.ValueKind);
            }

            Assert.Equal(Forbidden, (await person.Client.PostAsync("parts", PartOf($"{role}"))).Refusal);
        }

        var local = await SignInAtAsync("local", Organization.FacilityId, Role.FacilityAdmin);
        Assert.Equal(Forbidden, (await local.Client.PostAsync("parts", PartOf("LOCAL"))).Refusal);
    }

    private async Task<Guid> AddAssetAsync(string code)
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "MCH", name = "Machines" });
        var created = await Admin.PostAsync("assets", new
        {
            code,
            name = $"Asset {code}",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"asset: {created.Status} {created.Body}");
        return created.Id;
    }

    private async Task<IReadOnlyList<(string?, int)>> GroupsAsync(string by) =>
        [.. ItemsOf(await Admin.ReadAsync($"parts/groups?by={by}"))
            .Select(row => (TextOf(row, "name"), row.GetProperty("parts").GetInt32()))];
}
