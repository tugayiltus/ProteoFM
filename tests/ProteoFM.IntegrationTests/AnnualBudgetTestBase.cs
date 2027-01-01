using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A budget of this year for the site, and orders of the filter from a supplier.</summary>
public abstract class AnnualBudgetTestBase(DatabaseFixture database) : CostTestBase(database)
{
    protected const string AnnualBudgets = "annual-budgets";

    private Person? buyer;
    private Guid supplier;

    protected object LineOf(decimal amount, string kind = "Part", int? month = null, Guid? facility = null) =>
        new { facilityId = facility ?? Organization.FacilityId, kind, month, amount };

    protected Task<Answer> TryAnnualBudgetAsync(OrganizationClient person, string currency, params object[] lines)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(AnnualBudgets, new { year = Today.Year, currency, lines });
    }

    protected async Task<Guid> DraftAsync(params object[] lines) =>
        (await SucceedAsync(TryAnnualBudgetAsync(Admin, Lira, lines), HttpStatusCode.Created)).Id;

    protected async Task<Guid> ApproveNewAsync(params object[] lines)
    {
        var budget = await DraftAsync(lines);
        await SucceedAsync(Admin.PostAsync($"{AnnualBudgets}/{budget}/approve", new { version = 1 }));
        return budget;
    }

    /// <summary>
    /// A bound amount moves on with the day. So a test that lets days pass starts in the new year when it would cross its first day.
    /// </summary>
    protected async Task KeepYearAsync(int days)
    {
        if (Today.AddDays(days).Year != Today.Year)
        {
            await GoToAsync(At(new DateOnly(Today.Year + 1, 1, 1)));
        }
    }

    protected static async Task<JsonElement> FiguresAsync(OrganizationClient person, Guid budget, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.ReadAsync($"{AnnualBudgets}/{budget}/figures{query}");
    }

    /// <summary>Planned, actual, open commitment and available. An unknown one is below zero.</summary>
    protected static (decimal Planned, decimal Actual, decimal Open, decimal Available) FigureOf(JsonElement figure) =>
        (NumberOf(figure, "planned"), KnownOf(figure, "actual"), KnownOf(figure, "openCommitment"),
            KnownOf(figure, "available"));

    protected static decimal KnownOf(JsonElement figure, string name) =>
        figure.GetProperty(name).ValueKind == JsonValueKind.Null ? -1 : NumberOf(figure, name);

    protected static JsonElement KindOf(JsonElement figures, string kind) =>
        Assert.Single(RowsOf(figures, "kinds"), row => TextOf(row, "kind") == kind).GetProperty("figure");

    /// <summary>An order that is sent and was approved by somebody else.</summary>
    /// <param name="request">The request to buy that the order fulfils, if there is one.</param>
    protected async Task<Guid> OrderAsync(decimal quantity, decimal price, string currency = Lira, Guid? request = null)
    {
        if (buyer is null)
        {
            buyer = await SignInAsync("buyer", Role.Purchaser);
            supplier = await AddVendorAsync("Alpha", new { kind = "Supplier", externalCode = "V-1" });
        }

        var order = (await SucceedAsync(
            buyer.Client.PostAsync("purchase-orders", new
            {
                facilityId = Organization.FacilityId,
                warehouseId = Store,
                vendorId = supplier,
                currency,
                deliveryAddress = "Gate 2",
                invoiceAddress = "Office 1",
                lines = new[]
                {
                    new
                    {
                        partId = Filter,
                        quantity,
                        requestId = request,
                        price = new { packSize = 1, packPrice = price, discountPercent = 0, taxPercent = 20, carriage = 0 },
                    },
                },
            }), HttpStatusCode.Created)).Body.GetProperty("order").GetProperty("id").GetGuid();
        await StepAsync(buyer.Client, order, "submit");
        await StepAsync(Admin, order, "approve");
        await StepAsync(buyer.Client, order, "send");
        return order;
    }

    protected Task ReceiveAsync(Guid order, decimal quantity) => SucceedAsync(TryReceiveAsync(order, quantity));

    protected async Task<Answer> TryReceiveAsync(Guid order, decimal quantity)
    {
        var read = await Admin.ReadAsync($"purchase-orders/{order}");
        var current = RowsOf(read, "versions")[0];
        return await Admin.PostAsync($"purchase-orders/{order}/receive", new
        {
            orderVersion = current.GetProperty("number").GetInt32(),
            version = read.GetProperty("order").GetProperty("version").GetInt32(),
            lines = new[]
            {
                new { orderLineId = RowsOf(current, "lines")[0].GetProperty("id").GetGuid(), binId = Shelf, quantity },
            },
        });
    }

    protected async Task StepAsync(OrganizationClient person, Guid order, string step, string? reason = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        var version = await VersionOfAsync("purchase_orders", order);
        await SucceedAsync(person.PostAsync(
            $"purchase-orders/{order}/{step}", reason is null ? new { version } : new { version, reason }));
    }
}
