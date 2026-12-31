using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.UnitTests;

/// <summary>
/// Shopping centre management, personnel management of its own, field sales and billing of consumption are left out
/// (ADR-0082). A test that fails here asks for a decision first: an area comes in with a new decision record, and a word
/// that means something else gets another name or leaves <c>tests/out-of-scope.json</c>.
/// </summary>
public sealed class ScopeTests
{
    [Theory]
    [InlineData("/api/v1/orgs/{orgId}/shops/{id}", "shopping centre management")]
    [InlineData("LeaseContractItem", "shopping centre management")]
    [InlineData("payroll_runs", "personnel management")]
    [InlineData("ApproveExpenseClaims", "personnel management")]
    [InlineData("sales.order_requested", "field sales")]
    [InlineData("SalesOpportunity", "field sales")]
    [InlineData("energyTariffId", "billing of consumption")]
    [InlineData("ManageBilling", "billing of consumption")]
    public void ANameOfAnAreaIsFound(string name, string area) => Assert.Equal([$"{name}: {area}"], OutOfScope.Find([name]));

    // What the product has: absences for the planning, the readings of a meter, the invoice address of an order, the trade
    // of an organization, and the time for which a message of the outbox is taken.
    [Theory]
    [InlineData("LeaveRequest")]
    [InlineData("meter_readings")]
    [InlineData("invoiceAddress")]
    [InlineData("Retail")]
    [InlineData("lease_id")]
    [InlineData("SmallParts")]
    public void ANameOfTheProductIsNot(string name) => Assert.Empty(OutOfScope.Find([name]));

    [Fact]
    public async Task TheContractHasNoSuchPathFieldOrChoice()
    {
        using var contract = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "openapi.json"), TestContext.Current.CancellationToken));
        var names = NamesIn(contract.RootElement).ToHashSet();

        // A path, a schema, a field, a parameter and a choice: the search reaches all of them.
        Assert.Superset(
            new HashSet<string>
            {
                "/api/v1/orgs/{orgId}/meters/{id}/readings", "MeterReadingKind", "invoiceAddress", "orgId", "Retail",
            },
            names);
        Assert.Empty(OutOfScope.Find(names));
    }

    [Fact]
    public void NoPermissionOrRoleOpensSuchAnArea() =>
        Assert.Empty(OutOfScope.Find([.. Enum.GetNames<Permission>(), .. Enum.GetNames<Role>()]));

    [Fact]
    public void NoTableOrColumnCollectsSuchData()
    {
        var builder = new DbContextOptionsBuilder<ProteoDbContext>();
        ModuleServices.ConfigureDatabase(builder, "Host=localhost;Database=model_only", migrationsAssembly: null);
        using var context = new ProteoDbContext(builder.Options, new TenantContext());
        var names = context.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetProperties().Select(property => property.Name)
                .Append(entity.ClrType.Name).Append(entity.GetTableName() ?? ""))
            .ToHashSet();

        Assert.Superset(new HashSet<string> { "meter_readings", "MeterReading", "InvoiceAddress" }, names);
        Assert.Empty(OutOfScope.Find(names));
    }

    [Fact]
    public void NoSettingOfTheInstallationTurnsSuchAnAreaOn()
    {
        var options = typeof(ModuleServices).Assembly.GetTypes()
            .Where(type => type.IsClass && type.Name.EndsWith("Options", StringComparison.Ordinal)).ToList();

        Assert.Contains(options, type => type.Name == "OutboundOptions");
        Assert.Empty(OutOfScope.Find(
            options.SelectMany(type => type.GetProperties().Select(property => property.Name).Append(type.Name))));
    }

    /// <summary>Everything in the document that a client can address or send, without the descriptions.</summary>
    private static IEnumerable<string> NamesIn(JsonElement node) => node.ValueKind switch
    {
        JsonValueKind.Array => node.EnumerateArray().SelectMany(NamesIn),
        JsonValueKind.Object => node.EnumerateObject().SelectMany(member => OwnNames(member).Concat(NamesIn(member.Value))),
        _ => [],
    };

    private static IEnumerable<string> OwnNames(JsonProperty member) => (member.Name, member.Value.ValueKind) switch
    {
        ("paths" or "schemas" or "properties", JsonValueKind.Object) => member.Value.EnumerateObject().Select(child => child.Name),
        ("enum" or "tags", JsonValueKind.Array) => member.Value.EnumerateArray()
            .Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString()!),
        ("name" or "operationId", JsonValueKind.String) => [member.Value.GetString()!],
        _ => [],
    };
}
