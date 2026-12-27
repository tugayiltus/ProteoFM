using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The database keeps the purchases apart by itself, also when a query names neither the vendor nor the version.</summary>
public sealed class PurchaseIsolationTests(DatabaseFixture database) : PurchaseTestBase(database)
{
    /// <summary>A person of a vendor buys for no queue, so no purchase request reaches the outside (ADR-0063).</summary>
    [Fact]
    public async Task APersonOfAVendorBuysForNoQueue()
    {
        var hired = await HireAsync("Beta");
        var outsider = (Guid)(await Organization.ExecuteAsync(
            "SELECT membership_id FROM org.vendor_accesses WHERE id = $1", hired.Access))!;
        var refused = await Admin.PostAsync("purchase-queues", new
        {
            facilityId = Organization.FacilityId,
            kind = "Maintenance",
            name = "Outside",
            categoryIds = new[] { Category },
            memberIds = new[] { outsider },
        });
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["memberIds"], refused.Fields);
    }

    [Fact]
    public async Task AVendorReadsOnlyWhatWasSentToIt()
    {
        var sent = await SendOrderAsync(LineOf(10));
        var draft = await DraftOrderAsync(LineOf(10));
        await AddOfferAsync(Supplier, PriceOf(5, vendorCode: "A-1"));
        await SucceedAsync(RequestPartAsync(Admin, 1), HttpStatusCode.Created);
        var other = await AddSupplierAsync("Beta", "V-2");
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);

        await using (var transaction = await connection.BeginTransactionAsync(Token))
        {
            await EnterAsync(connection, $"{Supplier}");
            Assert.Equal([sent], await IdsAsync(connection, "SELECT id FROM org.purchase_orders"));
            Assert.Equal([sent], await IdsAsync(connection, "SELECT order_id FROM org.purchase_order_versions"));
            Assert.Equal([sent], await IdsAsync(connection, "SELECT order_id FROM org.purchase_order_lines"));
            foreach (var table in new[] { "purchase_requests", "purchase_queues", "supplier_offers", "quote_lines" })
            {
                Assert.Empty(await IdsAsync(connection, $"SELECT id FROM org.{table}"));
            }

            Assert.Equal(0, await ChangeAsync(connection, draft));
        }

        await using (var transaction = await connection.BeginTransactionAsync(Token))
        {
            await EnterAsync(connection, $"{other}");
            Assert.Empty(await IdsAsync(connection, "SELECT id FROM org.purchase_orders"));
            Assert.Empty(await IdsAsync(connection, "SELECT order_id FROM org.purchase_order_lines"));
            Assert.Equal(0, await ChangeAsync(connection, sent));
        }
    }

    [Fact]
    public async Task AnotherOrganizationFindsNothing()
    {
        var order = await SendOrderAsync(LineOf(10));
        var organization = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(organization), organization);

        Assert.Empty(ItemsOf(await stranger.ReadAsync(Orders)));
        Assert.Equal(NotFound, (await stranger.GetAsync($"{Orders}/{order}")).Refusal);
        Assert.Equal(NotFound, (await MoveOrderAsync(stranger, order, "cancel", "Not mine.")).Refusal);
        Assert.Equal("Sent", await StateOfAsync(order));
    }

    /// <summary>E12: around the service, a decided version does not change, and nobody approves the own version.</summary>
    [Fact]
    public async Task TheDatabaseKeepsADecision()
    {
        var decided = await SendOrderAsync(LineOf(10));
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await EnterAsync(connection, "");
        await using var change = new NpgsqlCommand(
            "UPDATE org.purchase_order_versions SET delivery_address = 'Elsewhere' WHERE order_id = $1", connection)
        {
            Parameters = { new() { Value = decided } },
        };
        Assert.Equal(0, await change.ExecuteNonQueryAsync(Token));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(
            "UPDATE org.purchase_order_versions SET decided_by = submitted_by WHERE order_id = $1", decided));
        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    private async Task EnterAsync(NpgsqlConnection connection, string vendor)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.vendor_id', $2, true)", connection)
        {
            Parameters = { new() { Value = $"{Organization.Id}" }, new() { Value = vendor } },
        };
        await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<int> ChangeAsync(NpgsqlConnection connection, Guid order)
    {
        await using var command = new NpgsqlCommand(
            "UPDATE org.purchase_orders SET version = version + 1 WHERE id = $1", connection)
        {
            Parameters = { new() { Value = order } },
        };
        return await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task<IReadOnlyList<Guid>> IdsAsync(NpgsqlConnection connection, string query)
    {
        await using var command = new NpgsqlCommand(query, connection);
        await using var reader = await command.ExecuteReaderAsync(Token);
        List<Guid> ids = [];
        while (await reader.ReadAsync(Token))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }
}
