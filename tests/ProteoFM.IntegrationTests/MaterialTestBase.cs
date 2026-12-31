using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Helpers for templates that bring parts, a document, a vendor and an expected cost into work.</summary>
/// <param name="database">The database that all tests share.</param>
/// <param name="storage">Only for a test that stores files.</param>
public abstract class MaterialTestBase(DatabaseFixture database, StorageFixture? storage = null)
    : PurchaseTestBase(database, storage)
{
    protected const string Templates = "work-order-templates";

    protected static readonly Guid Seal = new("00000300-0000-0000-0000-000000000001");

    protected static object PartOf(Guid part, decimal quantity, decimal spare = 0, bool serial = false) =>
        new { partId = part, quantity, spareQuantity = spare, needsSerial = serial };

    protected Dictionary<string, object?> TemplateOf(
        string name, object? materials = null, Guid? procedure = null, object[]? followUps = null) => new()
        {
            ["name"] = name,
            ["title"] = "Change the filter",
            ["description"] = "Behind the door.",
            ["workTypeId"] = WorkType,
            ["priority"] = "High",
            ["procedureId"] = procedure,
            ["followUps"] = followUps,
            ["materials"] = materials,
        };

    protected async Task<Guid> AddTemplateAsync(
        string name, object? materials = null, Guid? procedure = null, object[]? followUps = null) =>
        (await SucceedAsync(
            Admin.PostAsync(Templates, TemplateOf(name, materials, procedure, followUps)), HttpStatusCode.Created)).Id;

    /// <summary>New work for the technician of the base.</summary>
    protected async Task<Guid> AddWorkAsync(Guid? template = null, Guid? asset = null, DateTimeOffset? dueAt = null) =>
        (await SucceedAsync(
            Admin.PostAsync("work-orders", new
            {
                facilityId = Organization.FacilityId,
                workTypeId = WorkType,
                priority = "Medium",
                title = "Change the filter",
                description = "Behind the door.",
                assetId = asset,
                dueAt,
                templateId = template,
                assignment = new { assigneeId = Member, teamId = (Guid?)null },
            }), HttpStatusCode.Created)).Id;

    protected Task SetNeedAsync(Guid work, decimal quantity, Guid? part = null, int version = 0) =>
        SucceedAsync(Admin.PutAsync($"work-orders/{work}/parts/{part ?? Part}", new { quantity, version }));

    protected Task PutOnShelfAsync(decimal quantity, Guid? part = null, Guid? bin = null) => SucceedAsync(
        Admin.PostAsync("stock/receive", new { partId = part ?? Part, binId = bin ?? Shelf, quantity }));

    protected async Task<Guid> ReserveAsync(Guid work, decimal quantity, Guid? part = null) => (await SucceedAsync(
        Admin.PostAsync(
            "stock/reserve", new { workOrderId = work, partId = part ?? Part, binId = Shelf, quantity }),
        HttpStatusCode.Created)).Id;

    protected Task<JsonElement> ReadMaterialsAsync(Guid work, OrganizationClient? person = null) =>
        (person ?? Admin).ReadAsync($"work-orders/{work}/materials");

    protected async Task<Answer> StartAsync(Guid work) => await Technician.PostAsync(
        $"work-orders/{work}/start", new { version = await VersionOfAsync("work_orders", work) });

    /// <summary>A procedure without a published version.</summary>
    protected async Task<Guid> AddProcedureAsync() => (await SucceedAsync(
        Admin.PostAsync("procedures", new { code = $"P-{Guid.NewGuid():N}"[..12], title = "Check the pump" }),
        HttpStatusCode.Created)).Id;

    protected async Task PublishProcedureAsync(Guid procedure, params object[] fields)
    {
        await SucceedAsync(Admin.PutAsync($"procedures/{procedure}/draft", new
        {
            version = await VersionOfAsync("procedures", procedure),
            definition = new
            {
                sections = new[] { new { id = new Guid("00000300-0000-0000-0000-000000000009"), title = "Pump", fields } },
            },
        }));
        await SucceedAsync(Admin.PostAsync(
            $"procedures/{procedure}/publish", new { version = await VersionOfAsync("procedures", procedure) }));
    }

    protected Task<long> CountAsync(string table) => CountWhereAsync(table, "true");

    /// <summary>The rows of this organization only, because other tests use the same database.</summary>
    protected async Task<long> CountWhereAsync(string table, string condition) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM org.{table} WHERE tenant_id = $1 AND {condition}", Organization.Id))!;
}
