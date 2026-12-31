using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// A filter for 500 lira on a shelf, a department, and an asset that belongs to it. Work on the asset is done by the technician
/// of the base.
/// </summary>
public abstract class CostTestBase(DatabaseFixture database) : VendorTestBase(database)
{
    protected const string Costs = "costs";
    protected const string Budgets = "budgets";
    protected const string Rates = "cost-rates";
    protected const string Lira = "TRY";

    private Guid category;

    protected Guid Department { get; private set; }

    protected Guid Machine { get; private set; }

    protected Guid Filter { get; private set; }

    protected Guid Store { get; private set; }

    protected Guid Shelf { get; private set; }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        if (Api.Clock.GetUtcNow().TimeOfDay < TimeSpan.FromHours(3))
        {
            // The hours that a test enters lie before the present time. Soon after midnight they would belong to yesterday.
            await GoToAsync(At(Today, 180));
        }

        category = (await SucceedAsync(
            Admin.PostAsync("asset-categories", new { code = "AIR", name = "Air" }), HttpStatusCode.Created)).Id;
        Department = await AddDepartmentAsync("OPS");
        Machine = await AddMachineAsync("AHU-1", new { departmentId = Department });
        Filter = (await SucceedAsync(
            Admin.PostAsync("parts", new { sku = "FLT", name = "Filter", unit = "Piece", unitCost = 500, currency = Lira }),
            HttpStatusCode.Created)).Body.GetProperty("part").GetProperty("id").GetGuid();
        Store = (await SucceedAsync(
            Admin.PostAsync("warehouses", new { facilityId = Organization.FacilityId, code = "MAIN", name = "Main store" }),
            HttpStatusCode.Created)).Id;
        Shelf = (await SucceedAsync(
            Admin.PostAsync($"warehouses/{Store}/bins", new { code = "A-1" }), HttpStatusCode.Created)).Id;
        await SucceedAsync(Admin.PostAsync("stock/receive", new { partId = Filter, binId = Shelf, quantity = 10 }));
    }

    protected static decimal NumberOf(JsonElement row, string name) => row.GetProperty(name).GetDecimal();

    protected static (HttpStatusCode, string) Refused(string code) => (HttpStatusCode.Conflict, code);

    protected async Task<Guid> AddDepartmentAsync(string code) =>
        (await SucceedAsync(Admin.PostAsync("departments", new { code, name = code }), HttpStatusCode.Created)).Id;

    protected Task<Answer> TryMachineAsync(string code, object? more = null) =>
        Admin.PostAsync("assets", Join(
            new
            {
                code,
                name = "Air handler",
                categoryId = category,
                facilityId = Organization.FacilityId,
                criticality = "Low",
            },
            more));

    protected async Task<Guid> AddMachineAsync(string code, object? more = null) =>
        (await SucceedAsync(TryMachineAsync(code, more), HttpStatusCode.Created)).Id;

    /// <summary>Work on an asset that the technician has started.</summary>
    protected async Task<Guid> StartWorkAsync(Guid? asset, object? more = null)
    {
        var work = (await SucceedAsync(
            Admin.PostAsync("work-orders", Join(
                new
                {
                    facilityId = Organization.FacilityId,
                    workTypeId = WorkType,
                    priority = "Medium",
                    title = "Change the filters",
                    description = "Two filters.",
                    assetId = asset,
                    assignment = new { assigneeId = Member, teamId = (Guid?)null },
                },
                more)),
            HttpStatusCode.Created)).Id;
        await ActAsync(Technician, work, "start");
        return work;
    }

    /// <summary>Two hours that ended just now, unless the test says when.</summary>
    protected Task AddTimeAsync(Guid work, int minutes = 120, DateTimeOffset? end = null)
    {
        var endedAt = end ?? Api.Clock.GetUtcNow();
        return SucceedAsync(
            Technician.PostAsync(
                $"work-orders/{work}/time-entries",
                new { startedAt = endedAt.AddMinutes(-minutes), endedAt, note = "Changed them." }),
            HttpStatusCode.Created);
    }

    /// <summary>Hands filters out for work, from the shelf unless the test names a bin, and returns the movement.</summary>
    protected async Task<Guid> IssueAsync(Guid work, decimal quantity, Guid? bin = null)
    {
        var held = await SucceedAsync(
            Admin.PostAsync("stock/reserve", new { workOrderId = work, partId = Filter, binId = bin ?? Shelf, quantity }),
            HttpStatusCode.Created);
        var issued = await SucceedAsync(Admin.PostAsync("stock/issue", new { reservationId = held.Id, quantity }));
        return issued.Body.GetProperty("movement").GetProperty("id").GetGuid();
    }

    protected Task ReturnAsync(Guid issue, decimal quantity) =>
        SucceedAsync(Admin.PostAsync("stock/return", new { issueId = issue, binId = Shelf, quantity }));

    /// <summary>The rate of the site from a day long ago, unless the test names another owner or day.</summary>
    protected Task<Answer> TryRateAsync(decimal hourlyRate, object? more = null, OrganizationClient? person = null) =>
        (person ?? Admin).PostAsync(Rates, Join(
            new { hourlyRate, currency = Lira, startsOn = "2020-01-01", facilityId = (Guid?)Organization.FacilityId }, more));

    protected Task AddRateAsync(decimal hourlyRate, object? more = null) =>
        SucceedAsync(TryRateAsync(hourlyRate, more), HttpStatusCode.Created);

    protected Task<Answer> TryCostAsync(decimal amount, object? more = null, OrganizationClient? person = null) =>
        (person ?? Admin).PostAsync(Costs, Join(
            new
            {
                facilityId = Organization.FacilityId,
                kind = "Other",
                costOn = Text(Today),
                amount,
                currency = Lira,
                description = "Crane",
            },
            more));

    protected async Task<Guid> AddCostAsync(decimal amount, object? more = null) =>
        (await SucceedAsync(TryCostAsync(amount, more), HttpStatusCode.Created)).Id;

    /// <summary>Labour, parts, outside service, further cost and the total in the one currency there is.</summary>
    protected static async Task<(decimal Labour, decimal Parts, decimal Outside, decimal Other, decimal Total)> SumAsync(
        OrganizationClient person, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        var total = Assert.Single(RowsOf(await person.ReadAsync($"{Costs}/summary{query}"), "totals"));
        return (NumberOf(total, "labour"), NumberOf(total, "parts"), NumberOf(total, "outsideService"),
            NumberOf(total, "other"), NumberOf(total, "total"));
    }

    protected static async Task<bool> HasNoCostAsync(OrganizationClient person, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        return RowsOf(await person.ReadAsync($"{Costs}/summary{query}"), "totals").Count == 0
            && ItemsOf(await person.ReadAsync($"{Costs}{query}")).Count == 0;
    }

    protected async Task<Person> SignInAtAsync(string name, Guid facility, Role role)
    {
        var person = await SignInAsync(name, Role.Requester);
        await Organization.GrantAsync(person.Member, facility, role);
        return person;
    }

    protected static Dictionary<string, object?> Join(object body, object? more)
    {
        ArgumentNullException.ThrowIfNull(body);
        var joined = body.GetType().GetProperties().ToDictionary(property => property.Name, property => property.GetValue(body));
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            joined[property.Name] = property.GetValue(more);
        }

        return joined;
    }
}
