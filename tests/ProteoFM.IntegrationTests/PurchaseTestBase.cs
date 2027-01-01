using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// A supplier, a part, a store with one bin and a purchaser. The administrator approves what the purchaser submits, and
/// receives it.
/// </summary>
public abstract class PurchaseTestBase(DatabaseFixture database, StorageFixture? storage = null)
    : VendorTestBase(database, storage)
{
    protected const string Orders = "purchase-orders";
    protected const string Requests = "purchase-requests";

    protected static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "purchase.wrong_status");

    protected Person Buyer { get; private set; } = null!;

    protected Guid Supplier { get; private set; }

    protected Guid Part { get; private set; }

    protected Guid Store { get; private set; }

    protected Guid Shelf { get; private set; }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Buyer = await SignInAsync("buyer", Role.Purchaser);
        Supplier = await AddSupplierAsync("Alpha", "V-1");
        Part = await AddPartAsync("FLT-1");
        Store = (await SucceedAsync(
            Admin.PostAsync("warehouses", new { facilityId = Organization.FacilityId, code = "MAIN", name = "Main store" }),
            HttpStatusCode.Created)).Id;
        Shelf = (await SucceedAsync(
            Admin.PostAsync($"warehouses/{Store}/bins", new { code = "A-1" }), HttpStatusCode.Created)).Id;
    }

    protected Task<Guid> AddSupplierAsync(string name, string externalCode) =>
        AddVendorAsync(name, new { kind = "Supplier", externalCode });

    protected async Task<Guid> AddPartAsync(string sku) =>
        (await SucceedAsync(
            Admin.PostAsync("parts", new { sku, name = $"Part {sku}", unit = "Piece" }), HttpStatusCode.Created))
        .Body.GetProperty("part").GetProperty("id").GetGuid();

    protected static object PriceOf(
        decimal packPrice, decimal packSize = 1, decimal discountPercent = 0, decimal taxPercent = 20, decimal carriage = 0,
        string? vendorCode = null) =>
        new { packSize, packPrice, discountPercent, taxPercent, carriage, vendorCode };

    /// <summary>A line with a price that somebody typed.</summary>
    protected object LineOf(decimal quantity, decimal packPrice = 5, Guid? request = null) =>
        new { partId = Part, quantity, requestId = request, price = PriceOf(packPrice) };

    protected Task<Answer> AskForOrderAsync(OrganizationClient person, params object[] lines)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(Orders, new
        {
            facilityId = Organization.FacilityId,
            warehouseId = Store,
            vendorId = Supplier,
            currency = "EUR",
            deliveryAddress = "Gate 2",
            invoiceAddress = "Office 1",
            lines,
        });
    }

    protected async Task<Guid> DraftOrderAsync(params object[] lines) => OrderIdOf(
        await SucceedAsync(AskForOrderAsync(Buyer.Client, lines), HttpStatusCode.Created));

    /// <summary>An order that was approved by somebody else and sent.</summary>
    protected async Task<Guid> SendOrderAsync(params object[] lines)
    {
        var order = await DraftOrderAsync(lines);
        await SendAsync(order);
        return order;
    }

    /// <param name="order">The order to send.</param>
    /// <param name="approver">Somebody else than whoever wrote it. The administrator when nobody is named.</param>
    protected async Task SendAsync(Guid order, OrganizationClient? approver = null)
    {
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "submit"));
        await SucceedAsync(MoveOrderAsync(approver ?? Admin, order, "approve"));
        await SucceedAsync(MoveOrderAsync(Buyer.Client, order, "send"));
    }

    /// <summary>A step on an order, with the present version of its record.</summary>
    protected async Task<Answer> MoveOrderAsync(OrganizationClient person, Guid order, string step, string? reason = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        var version = await VersionOfAsync("purchase_orders", order);
        return await person.PostAsync(
            $"{Orders}/{order}/{step}", reason is null ? new { version } : new { version, reason });
    }

    protected Task<JsonElement> ReadOrderAsync(Guid order) => Admin.ReadAsync($"{Orders}/{order}");

    protected async Task<string?> StateOfAsync(Guid order) =>
        TextOf((await ReadOrderAsync(order)).GetProperty("order"), "state");

    /// <summary>The body of a delivery for the first line of the current version, as the person has read it.</summary>
    protected async Task<object> DeliveryOfAsync(Guid order, decimal quantity, int? orderVersion = null)
    {
        var read = await ReadOrderAsync(order);
        var current = RowsOf(read, "versions")[0];
        return new
        {
            orderVersion = orderVersion ?? current.GetProperty("number").GetInt32(),
            version = read.GetProperty("order").GetProperty("version").GetInt32(),
            lines = new[] { new { orderLineId = RowsOf(current, "lines")[0].GetProperty("id").GetGuid(), binId = Shelf, quantity } },
        };
    }

    protected async Task<Answer> ReceiveAsync(Guid order, decimal quantity, int? orderVersion = null) =>
        await Admin.PostAsync($"{Orders}/{order}/receive", await DeliveryOfAsync(order, quantity, orderVersion));

    protected async Task<decimal> StockAsync() => (decimal)(await Organization.ExecuteAsync(
        "SELECT coalesce(sum(on_hand), 0) FROM org.stock_balances WHERE part_id = $1 AND bin_id = $2", Part, Shelf))!;

    protected async Task<long> MovementsAsync() => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.stock_movements WHERE part_id = $1", Part))!;

    protected static decimal NumberOf(JsonElement row, string name) => row.GetProperty(name).GetDecimal();

    protected static Guid IdOf(JsonElement row, string name = "id") => row.GetProperty(name).GetGuid();

    protected static Guid OrderIdOf(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return IdOf(answer.Body.GetProperty("order"));
    }

    /// <summary>An offer that holds from yesterday until in a month, with one line for the part.</summary>
    protected async Task<JsonElement> AddOfferAsync(Guid vendor, object price, string currency = "EUR") =>
        (await SucceedAsync(
            Buyer.Client.PostAsync("supplier-offers", new
            {
                vendorId = vendor,
                currency,
                validFrom = Text(Today.AddDays(-1)),
                validUntil = Text(Today.AddDays(30)),
                lines = new[] { new { partId = Part, price } },
            }), HttpStatusCode.Created)).Body;

    protected static Guid QuoteOf(JsonElement offer) => IdOf(Assert.Single(RowsOf(offer, "lines")));

    /// <summary>The offer ended yesterday.</summary>
    protected Task<object?> EndOfferAsync(JsonElement offer) => Organization.ExecuteAsync(
        "UPDATE org.supplier_offers SET valid_until = $2 WHERE id = $1", IdOf(offer), Today.AddDays(-1));

    protected Task<Answer> RequestPartAsync(
        OrganizationClient person, decimal quantity, Guid? work = null, Guid? category = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(Requests, new
        {
            facilityId = Organization.FacilityId,
            partId = Part,
            quantity,
            workOrderId = work,
            categoryId = category,
        });
    }

    protected async Task<JsonElement> ReadRequestAsync(Guid request) => Assert.Single(
        ItemsOf(await Admin.ReadAsync(Requests)), row => IdOf(row) == request);
}
