using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization that connects outside systems, and the systems themselves. They have a key and no session.</summary>
public abstract class IntegrationTestBase(DatabaseFixture database, StorageFixture? storage = null)
    : PurchaseTestBase(database, storage)
{
    protected const string Connectors = "integrations/connectors";
    protected const string Inbox = "integrations/events";
    private const string KeyHeader = "X-Integration-Key";

    protected static readonly (HttpStatusCode, string) InvalidKey = (HttpStatusCode.Unauthorized, "integration.key_invalid");

    protected static readonly (HttpStatusCode, string) MissingScope =
        (HttpStatusCode.Forbidden, "integration.scope_missing");

    protected static readonly string[] EveryScope =
        ["ReadDatasets", "ReadCosts", "SendOrders", "SendParts", "SendSamples", "SendMachineEvents"];

    protected object ConnectorOf(string source, string[] scopes, params Guid[] sites) => new
    {
        name = $"System {source}",
        sourceSystem = source,
        scopes,
        facilityIds = sites is { Length: > 0 } ? sites : [Organization.FacilityId],
        validDays = 30,
    };

    /// <summary>The administrator of another organization.</summary>
    protected async Task<OrganizationClient> StrangerAsync() => (await StrangerWithSiteAsync()).Client;

    protected async Task<(OrganizationClient Client, TestOrganization Organization)> StrangerWithSiteAsync()
    {
        var other = await TestOrganization.CreateAsync(Database);
        return (new OrganizationClient(await Api.SignInAsync(other), other), other);
    }

    protected async Task<Connection> ConnectAsync(string source = "erp", string[]? scopes = null, params Guid[] sites)
    {
        var issued = await SucceedAsync(
            Admin.PostAsync(Connectors, ConnectorOf(source, scopes ?? EveryScope, sites)), HttpStatusCode.Created);
        return ConnectionOf(issued);
    }

    protected static Connection ConnectionOf(Answer issued)
    {
        ArgumentNullException.ThrowIfNull(issued);
        return new Connection(IdOf(issued.Body.GetProperty("connector")), TextOf(issued.Body, "key")!);
    }

    protected async Task<Answer> RevokeAsync(Connection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var version = await VersionOfAsync("connectors", connection.Id);
        return await SucceedAsync(Admin.PostAsync($"{Connectors}/{connection.Id}/revoke", new { version }));
    }

    /// <summary>Calls the interface for outside systems the way a server does: without cookies or an antiforgery token.</summary>
    protected async Task<Answer> CallAsync(HttpMethod method, string path, string? key, object? body = null)
    {
        using var client = Api.CreateClient();
        using var request = new HttpRequestMessage(method, $"/api/v1/{path}");
        if (key is not null)
        {
            request.Headers.Add(KeyHeader, key);
        }

        request.Content = body is null ? null : JsonContent.Create(body);
        return await OrganizationClient.AnswerAsync(
            client.SendAsync(request, TestContext.Current.CancellationToken));
    }

    protected Task<Answer> FetchAsync(Connection connection, string path)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return CallAsync(HttpMethod.Get, path, connection.Key);
    }

    protected Task<Answer> PushAsync(Connection connection, string path, object body)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return CallAsync(HttpMethod.Post, path, connection.Key, body);
    }

    /// <summary>An order of an outside system for the store, the supplier and the part of <see cref="PurchaseTestBase"/>.</summary>
    protected object OrderEvent(
        string key, long version = 1, decimal quantity = 4, string sku = "FLT-1", Guid? site = null) => new
        {
            kind = "Order",
            key,
            version,
            facilityId = site ?? Organization.FacilityId,
            order = new
            {
                supplierCode = "V-1",
                warehouseCode = "MAIN",
                currency = "EUR",
                deliveryAddress = "Gate 2",
                invoiceAddress = "Office 1",
                lines = new[] { new { quantity, sku, price = PriceOf(5) } },
            },
        };

    protected Task<Answer> SendEventAsync(Connection connection, object entry) => PushAsync(connection, Inbox, entry);

    protected async Task<long> CountAsync(string table) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM org.{table} WHERE tenant_id = $1", Organization.Id))!;

    protected static string[] TextsOf(JsonElement row, string name) =>
        [.. row.GetProperty(name).EnumerateArray().Select(value => value.GetString()!)];

    protected sealed record Connection(Guid Id, string Key);
}
