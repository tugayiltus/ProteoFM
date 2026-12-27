using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds helpers for parts, stores and bins. The administrator keeps the catalogue.</summary>
public abstract class StockTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    protected static readonly (HttpStatusCode, string) Outdated = (HttpStatusCode.Conflict, "version.conflict");

    /// <summary>A person who has the role at one facility only.</summary>
    protected async Task<Person> SignInAtAsync(string name, Guid facility, Role role)
    {
        var person = await SignInAsync(name, Role.Requester);
        await Organization.GrantAsync(person.Member, facility, role);
        return person;
    }

    protected async Task<Guid> AddPartAsync(string sku, object? more = null)
    {
        var created = await Admin.PostAsync("parts", PartOf(sku, more));
        Assert.True(created.Status == HttpStatusCode.Created, $"part: {created.Status} {created.Body}");
        return IdOf(created);
    }

    /// <summary>A part that is counted in pieces, with other values for the properties that <paramref name="more"/> names.</summary>
    protected static Dictionary<string, object?> PartOf(string sku, object? more = null)
    {
        var body = new Dictionary<string, object?> { ["sku"] = sku, ["name"] = $"Part {sku}", ["unit"] = "Piece" };
        foreach (var property in more?.GetType().GetProperties() ?? [])
        {
            body[property.Name] = property.GetValue(more);
        }

        return body;
    }

    protected static Guid IdOf(Answer part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return part.Body.GetProperty("part").GetProperty("id").GetGuid();
    }

    protected async Task<Guid> AddWarehouseAsync(string code, Guid? facility = null)
    {
        var created = await Admin.PostAsync(
            "warehouses", new { facilityId = facility ?? Organization.FacilityId, code, name = $"Store {code}" });
        Assert.True(created.Status == HttpStatusCode.Created, $"warehouse: {created.Status} {created.Body}");
        return created.Id;
    }

    protected async Task<Guid> AddBinAsync(Guid warehouse, string code)
    {
        var created = await Admin.PostAsync($"warehouses/{warehouse}/bins", new { code });
        Assert.True(created.Status == HttpStatusCode.Created, $"bin: {created.Status} {created.Body}");
        return created.Id;
    }

    protected static async Task<IReadOnlyList<string?>> SkusAsync(OrganizationClient person, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        return [.. ItemsOf(await person.ReadAsync($"parts{query}")).Select(row => TextOf(row, "sku"))];
    }

    protected async Task ReceiveAsync(Guid part, Guid bin, decimal quantity)
    {
        var answer = await Admin.PostAsync("stock/receive", new { partId = part, binId = bin, quantity });
        Assert.True(answer.Status == HttpStatusCode.OK, $"receive: {answer.Status} {answer.Body}");
    }

    /// <summary>What lies in a bin and what of it is reserved, as the database has it.</summary>
    protected async Task<(decimal OnHand, decimal Reserved)> StockAsync(Guid part, Guid bin) =>
        ((decimal)(await Organization.ExecuteAsync(
            "SELECT coalesce(sum(on_hand), 0) FROM org.stock_balances WHERE part_id = $1 AND bin_id = $2", part, bin))!,
        (decimal)(await Organization.ExecuteAsync(
            "SELECT coalesce(sum(reserved), 0) FROM org.stock_balances WHERE part_id = $1 AND bin_id = $2", part, bin))!);

    protected async Task<long> MovementsAsync(Guid part) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.stock_movements WHERE part_id = $1", part))!;

    protected static decimal NumberOf(JsonElement row, string name) => row.GetProperty(name).GetDecimal();
}
