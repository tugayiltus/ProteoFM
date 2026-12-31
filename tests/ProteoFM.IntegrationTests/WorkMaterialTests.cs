using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>WB5: what a template brings into work, and whether the parts are there before it starts.</summary>
public sealed class WorkMaterialTests(DatabaseFixture database, StorageFixture storage)
    : MaterialTestBase(database, storage), IClassFixture<StorageFixture>
{
    private static readonly (HttpStatusCode, string) PartsMissing = (HttpStatusCode.Conflict, "work_order.parts_missing");

    [Fact]
    public async Task ATemplateCarriesPartsCostDocumentAndVendorIntoTheWork()
    {
        var bearing = await AddPartAsync("BRG-1");
        var (procedure, document) = await PublishWithDocumentAsync();
        var template = await AddTemplateAsync(
            "Filter",
            new
            {
                parts = new[] { PartOf(Part, 2, spare: 1), PartOf(bearing, 1, serial: true) },
                expectedCost = 450.5m,
                currency = "TRY",
                documentId = document,
                vendorId = Supplier,
                requiresParts = true,
            },
            procedure);

        var stored = (await Admin.ReadAsync($"{Templates}/{template}")).GetProperty("materials");
        var materials = await ReadMaterialsAsync(await AddWorkAsync(template));

        Assert.Equal([bearing, Part], RowsOf(stored, "parts").Select(row => IdOf(row, "partId")));
        foreach (var read in new[] { stored, materials })
        {
            Assert.Equal((450.5m, "TRY"), (NumberOf(read, "expectedCost"), TextOf(read, "currency")));
            Assert.Equal(document, IdOf(read.GetProperty("document")));
            Assert.Equal(Supplier, IdOf(read.GetProperty("vendor")));
            Assert.True(read.GetProperty("requiresParts").GetBoolean());
        }

        Assert.Equal(procedure, materials.GetProperty("procedureId").GetGuid());
        var parts = RowsOf(materials, "parts");
        Assert.Equal(["BRG-1", "FLT-1"], parts.Select(row => TextOf(row, "sku")));
        Assert.Equal([(1m, 0m, true), (2m, 1m, false)], parts.Select(row =>
            (NumberOf(row, "needed"), NumberOf(row, "spare"), row.GetProperty("needsSerial").GetBoolean())));
    }

    /// <summary>WB5: what was expected stays apart from what was paid, also after the work is closed.</summary>
    [Fact]
    public async Task AnExpectedCostIsNeverCountedAsACost()
    {
        var work = await AddWorkAsync(await AddTemplateAsync("Filter", new { expectedCost = 900, currency = "TRY" }));

        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "submit", version => new { version, solution = "Done." });
        await ActAsync(Admin, work, "close");

        Assert.Equal(900, NumberOf(await ReadMaterialsAsync(work), "expectedCost"));
        Assert.Equal(0, await CountAsync("cost_entries"));
        Assert.Empty(RowsOf(await Admin.ReadAsync("costs/summary"), "totals"));
    }

    [Fact]
    public async Task ALaterChangeOfTheTemplateChangesNoWork()
    {
        var template = await AddTemplateAsync("Filter", new { parts = new[] { PartOf(Part, 2) } });
        var before = await AddWorkAsync(template);

        // A body without the materials, as from a screen that does not know them, leaves them as they are.
        var silent = TemplateOf("Filter");
        silent.Remove("materials");
        silent["version"] = 1;
        silent["isActive"] = true;
        await SucceedAsync(Admin.PutAsync($"{Templates}/{template}", silent));
        var kept = await AddWorkAsync(template);
        var changed = new Dictionary<string, object?>(silent)
        {
            ["version"] = 2,
            ["materials"] = new { parts = new[] { PartOf(Part, 5) } },
        };
        await SucceedAsync(Admin.PutAsync($"{Templates}/{template}", changed));
        var after = await AddWorkAsync(template);

        Assert.Equal([2m, 2m, 5m], new[]
        {
            await NeededAsync(before), await NeededAsync(kept), await NeededAsync(after),
        });
    }

    /// <summary>Applying a template to work adds what is missing there, and takes no need away that somebody wrote down.</summary>
    [Fact]
    public async Task AnAppliedTemplateKeepsTheNeedOfTheWork()
    {
        var bearing = await AddPartAsync("BRG-1");
        var template = await AddTemplateAsync(
            "Filter", new { parts = new[] { PartOf(Part, 2), PartOf(bearing, 1) } });
        var work = await AddWorkAsync();
        await SetNeedAsync(work, 7);

        await SucceedAsync(Admin.PostAsync($"work-orders/{work}/template", new
        {
            version = await VersionOfAsync("work_orders", work),
            templateId = template,
            templateVersion = 1,
            isConfirmed = true,
        }));

        Assert.Equal(
            [("BRG-1", 1m), ("FLT-1", 7m)],
            RowsOf(await ReadMaterialsAsync(work), "parts").Select(row => (TextOf(row, "sku"), NumberOf(row, "needed"))));
    }

    [Fact]
    public async Task ATemplateRefusesWhatItCannotCarry()
    {
        var oil = (await SucceedAsync(
            Admin.PostAsync("parts", new { sku = "OIL", name = "Oil", unit = "Liter" }), HttpStatusCode.Created))
            .Body.GetProperty("part").GetProperty("id").GetGuid();
        var (_, foreign) = await PublishWithDocumentAsync();
        var (procedure, _) = await PublishWithDocumentAsync();

        await AssertRefusedAsync("parts", new { parts = new[] { PartOf(Guid.NewGuid(), 1) } });
        await AssertRefusedAsync("parts", new { parts = new[] { PartOf(Part, 1), PartOf(Part, 2) } });
        await AssertRefusedAsync("quantity", new { parts = new[] { PartOf(Part, 0) } });
        await AssertRefusedAsync("spareQuantity", new { parts = new[] { PartOf(Part, 1, spare: 0.5m) } });
        await AssertRefusedAsync("needsSerial", new { parts = new[] { PartOf(oil, 1, serial: true) } });
        await AssertRefusedAsync("currency", new { expectedCost = 5 });
        await AssertRefusedAsync("documentId", new { documentId = foreign });
        await AssertRefusedAsync("vendorId", new { vendorId = Guid.NewGuid() });
        Assert.Equal(0, await CountWhereAsync("work_order_templates", "name = 'Filter'"));

        async Task AssertRefusedAsync(string field, object materials)
        {
            var answer = await Admin.PostAsync(Templates, TemplateOf("Filter", materials, procedure));
            Assert.Equal([field], answer.Fields);
        }
    }

    /// <summary>An expected cost and a vendor are shown with the same rights as real ones.</summary>
    [Fact]
    public async Task WhoSeesNoCostsSeesNoExpectedOnes()
    {
        var work = await AddWorkAsync(await AddTemplateAsync(
            "Filter", new { parts = new[] { PartOf(Part, 2) }, expectedCost = 900, currency = "TRY", vendorId = Supplier }));
        var stranger = await SignInAsync("other", Role.Technician);

        var read = await ReadMaterialsAsync(work, Technician);

        foreach (var hidden in new[] { "expectedCost", "currency", "vendor" })
        {
            Assert.Equal(JsonValueKind.Null, read.GetProperty(hidden).ValueKind);
        }

        Assert.Equal(NotFound, (await stranger.Client.GetAsync($"work-orders/{work}/materials")).Refusal);
    }

    /// <summary>The parts of a template belong to the stock. Whoever may not see it neither reads nor replaces them.</summary>
    [Fact]
    public async Task WhoSeesNoStockSeesAndChangesNoPartsOfATemplate()
    {
        var template = await AddTemplateAsync("Filter", new { parts = new[] { PartOf(Part, 2) } });
        var clerk = await SignInAsync("clerk", Role.Requester);
        await GiveOwnRoleAsync(
            clerk, "Templates", facility: null, nameof(Permission.ViewWorkOrders), nameof(Permission.ManageWorkOrders),
            nameof(Permission.ManageCategories));
        var change = TemplateOf("Filter", new { parts = new[] { PartOf(Part, 5) } });
        change["version"] = 1;

        Assert.Equal(["parts"], (await clerk.Client.PutAsync($"{Templates}/{template}", change)).Fields);
        change["materials"] = new { requiresParts = true };
        var saved = await SucceedAsync(clerk.Client.PutAsync($"{Templates}/{template}", change));

        Assert.Empty(RowsOf(saved.Body.GetProperty("materials"), "parts"));
        var kept = (await Admin.ReadAsync($"{Templates}/{template}")).GetProperty("materials");
        Assert.Equal(2, NumberOf(Assert.Single(RowsOf(kept, "parts")), "quantity"));
    }

    /// <summary>The people of the work can open only the files of the procedure that it follows.</summary>
    [Fact]
    public async Task ADocumentOfAnEarlierProcedureIsNotNamed()
    {
        var (procedure, document) = await PublishWithDocumentAsync();
        var work = await AddWorkAsync(await AddTemplateAsync("Filter", new { documentId = document }, procedure));

        await SucceedAsync(Admin.PutAsync(
            $"work-orders/{work}/procedure", new { version = await VersionOfAsync("work_orders", work) }));

        var read = await ReadMaterialsAsync(work);
        Assert.Equal(JsonValueKind.Null, read.GetProperty("document").ValueKind);
        Assert.Equal(JsonValueKind.Null, read.GetProperty("procedureId").ValueKind);
    }

    /// <summary>WB5: without a reservation the missing quantity is shown, and the person can ask for it to be bought.</summary>
    [Fact]
    public async Task TheMissingQuantityIsShownAndOnlyOfferedForPurchase()
    {
        await PutOnShelfAsync(1);
        var work = await AddWorkAsync(await AddTemplateAsync("Filter", new { parts = new[] { PartOf(Part, 2, spare: 1) } }));

        var read = await ReadMaterialsAsync(work);
        var part = Assert.Single(RowsOf(read, "parts"));

        Assert.False(read.GetProperty("isEnough").GetBoolean());
        Assert.True(read.GetProperty("canRequestPurchase").GetBoolean());
        Assert.Equal(
            (0m, 3m, 1m, 2m),
            (NumberOf(part, "reserved"), NumberOf(part, "notReserved"), NumberOf(part, "available"), NumberOf(part, "missing")));
        Assert.Equal((0, 0), (await CountAsync("purchase_requests"), await CountAsync("purchase_orders")));

        // The purchase request offers the same quantity, with the spare one.
        var need = Assert.Single((await Admin.ReadAsync($"work-orders/{work}/purchase-needs")).EnumerateArray());
        Assert.Equal((3m, 2m), (NumberOf(need, "needed"), NumberOf(need, "missing")));
        await SucceedAsync(RequestPartAsync(Admin, 2, work), HttpStatusCode.Created);
        Assert.Equal((1, 0), (await CountAsync("purchase_requests"), await CountAsync("purchase_orders")));
    }

    [Fact]
    public async Task WorkThatAsksForItsPartsStartsOnlyWhenTheyAreThere()
    {
        var parts = new[] { PartOf(Part, 2) };
        var strict = await AddWorkAsync(await AddTemplateAsync("Strict", new { parts, requiresParts = true }));
        var loose = await AddWorkAsync(await AddTemplateAsync("Loose", new { parts }));

        Assert.Equal(PartsMissing, (await StartAsync(strict)).Refusal);
        await PutOnShelfAsync(1);
        Assert.Equal(PartsMissing, (await StartAsync(strict)).Refusal);
        await PutOnShelfAsync(1);
        await ReserveAsync(strict, 1);
        Assert.True((await ReadMaterialsAsync(strict)).GetProperty("isEnough").GetBoolean());
        await SucceedAsync(StartAsync(strict));

        await ActAsync(Technician, strict, "submit", version => new { version, solution = "Done." });
        await ActAsync(Admin, strict, "close");
        await ReserveAsync(await AddWorkAsync(), 2);
        Assert.False((await ReadMaterialsAsync(loose)).GetProperty("isEnough").GetBoolean());
        await SucceedAsync(StartAsync(loose));
    }

    /// <summary>WB5-T: while a request waits for its approval, nothing is bought for it, neither by itself nor by a person.</summary>
    [Fact]
    public async Task NothingIsBoughtWhileTheApprovalIsPending()
    {
        var request = await RequestAsync(Admin);
        await Organization.ExecuteAsync(
            "INSERT INTO org.part_needs (tenant_id, work_order_id, part_id, quantity, changed_by, changed_at, version) "
            + "SELECT $1, $2, $3, 5, id, now(), 1 FROM identity.users WHERE email = $4",
            Organization.Id, request, Part, EmailOf("admin"));

        var read = await ReadMaterialsAsync(request);
        var asked = await RequestPartAsync(Admin, 5, request);

        Assert.Equal(5, NumberOf(Assert.Single(RowsOf(read, "parts")), "missing"));
        Assert.False(read.GetProperty("canRequestPurchase").GetBoolean());
        Assert.Equal((HttpStatusCode.Conflict, "work_order.wrong_status"), asked.Refusal);
        Assert.Equal((0, 0), (await CountAsync("purchase_requests"), await CountAsync("purchase_orders")));
    }

    private async Task<decimal> NeededAsync(Guid work) =>
        NumberOf(Assert.Single(RowsOf(await ReadMaterialsAsync(work), "parts")), "needed");

    private async Task<(Guid Procedure, Guid Document)> PublishWithDocumentAsync()
    {
        var procedure = await AddProcedureAsync();
        var document = (await SucceedAsync(
            UploadAsync(Admin, $"procedures/{procedure}/files", "manual.pdf"), HttpStatusCode.Created)).Id;
        await Organization.PassFilesAsync();
        await PublishProcedureAsync(
            procedure, new { type = "yesNo", id = Seal, phase = "Work", label = "Is it dry?", documentId = document });
        return (procedure, document);
    }
}
