using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class CategoryTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task ACategoryHasAttributesInOrder()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CreateAsync(client, "PUMP");
        await CreateAsync(client, "FAN");

        var changed = await ReplaceAsync(client, category, Number("power", "kW"), Choice("shape", "Round", "Square"));
        var read = await client.ReadAsync($"asset-categories/{category.Id}");
        var listed = await client.ReadAsync("asset-categories?search=pum&active=true");
        var second = await client.ReadAsync("asset-categories?pageSize=1&page=2");

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal(category.Version + 1, changed.Version);
        Assert.Equal(["power", "shape"], Keys(read));
        var power = read.GetProperty("attributes")[0];
        Assert.Equal("kW", power.GetProperty("unit").GetString());
        Assert.Equal("Physical", power.GetProperty("group").GetString());
        Assert.Equal("Number", power.GetProperty("type").GetString());
        Assert.Equal(category.Id, Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(2, second.GetProperty("total").GetInt32());
        Assert.Equal(category.Id, Assert.Single(second.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(3L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND subject_type = 'asset_category'",
            organization.Id));
    }

    [Fact]
    public async Task AnAttributeWithValuesBecomesInactiveAndKeepsThem()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await ReplaceAsync(
            client, await CreateAsync(client, "PUMP"), Number("power", "kW"), Number("spare", "kW"));
        var power = category.Body.GetProperty("attributes")[0].GetProperty("id").GetGuid();
        await StoreValueAsync(organization, power);

        var emptied = await ReplaceAsync(client, category);
        var restored = await ReplaceAsync(client, emptied, Number("power", "kW", "Rated power"));

        var kept = Assert.Single(emptied.Body.GetProperty("attributes").EnumerateArray());
        Assert.Equal(power, kept.GetProperty("id").GetGuid());
        Assert.False(kept.GetProperty("isActive").GetBoolean());
        Assert.Equal(1L, await CountValuesAsync(organization));
        var active = Assert.Single(restored.Body.GetProperty("attributes").EnumerateArray());
        Assert.Equal(power, active.GetProperty("id").GetGuid());
        Assert.True(active.GetProperty("isActive").GetBoolean());
        Assert.Equal("Rated power", active.GetProperty("label").GetString());
    }

    [Fact]
    public async Task TheMeaningOfStoredValuesCannotChange()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await ReplaceAsync(
            client, await CreateAsync(client, "PUMP"), Number("power", "kW"), Number("spare", "kW"));
        await StoreValueAsync(organization, category.Body.GetProperty("attributes")[0].GetProperty("id").GetGuid());

        var otherType = await ReplaceAsync(client, category, Text("power"), Number("spare", "kW"));
        var otherUnit = await ReplaceAsync(client, category, Number("power", "W"), Number("spare", "kW"));
        var unused = await ReplaceAsync(client, category, Number("power", "kW"), Text("spare"));

        Assert.Equal((HttpStatusCode.Conflict, "category.attribute_in_use"), otherType.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "category.attribute_in_use"), otherUnit.Refusal);
        Assert.Equal(HttpStatusCode.OK, unused.Status);
        Assert.Equal("Text", unused.Body.GetProperty("attributes")[1].GetProperty("type").GetString());
    }

    [Fact]
    public async Task AttributesThatMakeNoSenseAreRefused()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CreateAsync(client, "PUMP");

        Assert.Equal(["attributes[0].options"], (await ReplaceAsync(client, category, Choice("shape"))).Fields);
        Assert.Equal(["attributes[0].options"], (await ReplaceAsync(client, category, Choice("shape", "A", " A "))).Fields);
        Assert.Equal(["attributes[0].options"], (await ReplaceAsync(client, category, Choice("shape", " "))).Fields);
        Assert.Equal(["attributes[0].unit"], (await ReplaceAsync(
            client, category, Attribute("name", "Text", "kW", [], "Name"))).Fields);
        Assert.Equal(["attributes[0].label"], (await ReplaceAsync(client, category, Number("power", null, " "))).Fields);
        Assert.Equal(["attributes[0].key"], (await ReplaceAsync(client, category, Text("Not a key"))).Fields);
        Assert.Equal(["attributes[1].key"], (await ReplaceAsync(client, category, Text("same"), Text("same"))).Fields);
        Assert.Equal(["attributes"], (await ReplaceAsync(
            client, category, [.. Enumerable.Range(0, 101).Select(number => Text($"a{number}"))])).Fields);
        Assert.Equal(["code", "name"], (await client.PostAsync(
            "asset-categories", new { code = "", name = new string('x', 201) })).Fields);
    }

    [Fact]
    public async Task TheKindOfValueAndTheGroupAreSentByTheirNames()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CreateAsync(client, "PUMP");

        var number = await ReplaceAsync(client, category, new { key = "power", group = "Physical", label = "Power", type = 99 });
        var noType = await ReplaceAsync(client, category, new { key = "power", group = "Physical", label = "Power" });
        var noGroup = await ReplaceAsync(client, category, new { key = "power", label = "Power", type = "Number" });

        Assert.Equal(HttpStatusCode.BadRequest, number.Status);
        Assert.Equal(HttpStatusCode.BadRequest, noType.Status);
        Assert.Equal(HttpStatusCode.BadRequest, noGroup.Status);
    }

    [Fact]
    public async Task ACategoryIsChangedAndSwitchedWithItsVersion()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var foreign = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        using var foreignBrowser = await api.SignInAsync(foreign);
        var client = new OrganizationClient(browser, organization);
        var other = await CreateAsync(new OrganizationClient(foreignBrowser, foreign), "PUMP");
        var category = await CreateAsync(client, "PUMP");
        await CreateAsync(client, "FAN");

        var taken = await client.PutAsync(
            $"asset-categories/{category.Id}", new { version = category.Version, code = "FAN", name = "Pumps" });
        var renamed = await client.PutAsync(
            $"asset-categories/{category.Id}", new { version = category.Version, code = "PUMP", name = "Pumps" });
        var stale = await ReplaceAsync(client, category, Text("name"));
        var closed = await SwitchAsync(client, renamed, "deactivate");
        var active = await client.ReadAsync("asset-categories?active=true");
        var opened = await SwitchAsync(client, closed, "activate");

        Assert.Equal((HttpStatusCode.Conflict, "category.code_taken"), taken.Refusal);
        Assert.Equal("Pumps", renamed.Body.GetProperty("name").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.False(closed.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal(1, active.GetProperty("total").GetInt32());
        Assert.True(opened.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (await client.GetAsync($"asset-categories/{other.Id}")).Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (await ReplaceAsync(client, other)).Refusal);
    }

    [Theory]
    [InlineData(Role.FacilityAdmin, true)]
    [InlineData(Role.Technician, true)]
    [InlineData(Role.Requester, false)]
    public async Task OnlyTheOrganizationAdministratorChangesCategories(Role role, bool canRead)
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var email = $"person@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        using var administrator = await api.SignInAsync(organization);
        using var browser = await api.SignInAsync(organization, email);
        var category = await CreateAsync(new OrganizationClient(administrator, organization), "PUMP");
        var client = new OrganizationClient(browser, organization);
        var expected = canRead ? HttpStatusCode.OK : HttpStatusCode.Forbidden;

        Assert.Equal(expected, (await client.GetAsync("asset-categories")).Status);
        Assert.Equal(expected, (await client.GetAsync($"asset-categories/{category.Id}")).Status);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await TryCreateAsync(client, "FAN")).Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await ReplaceAsync(client, category)).Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await SwitchAsync(client, category, "deactivate")).Refusal);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("attributes")]
    [InlineData("deactivate")]
    public async Task ARightThatEndsWhileTheRequestWaitsNoLongerCounts(string action)
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var second = $"second@{organization.Slug}.test";
        await organization.AddMemberAsync(second, Role.OrgAdmin);
        using var browser = await api.SignInAsync(organization, second);
        var client = new OrganizationClient(browser, organization);
        var category = await CreateAsync(client, "PUMP");
        await using var held = await HeldOrganization.HoldAsync(database, organization);

        var request = action switch
        {
            "create" => TryCreateAsync(client, "FAN"),
            "update" => client.PutAsync(
                $"asset-categories/{category.Id}", new { version = category.Version, code = "PUMP", name = "New" }),
            "attributes" => ReplaceAsync(client, category, Text("name")),
            _ => SwitchAsync(client, category, action),
        };
        await held.EndRolesAsync(second);

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await request).Refusal);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static object Text(string key) => Attribute(key, "Text", null, [], key);

    private static object Number(string key, string? unit, string? label = null) =>
        Attribute(key, "Number", unit, [], label ?? key);

    private static object Choice(string key, params string[] options) => Attribute(key, "Choice", null, options, key);

    private static object Attribute(string key, string type, string? unit, string[] options, string label) =>
        new { key, group = "Physical", label, type, unit, options, isRequired = false };

    private static IEnumerable<string?> Keys(JsonElement category) =>
        category.GetProperty("attributes").EnumerateArray().Select(item => item.GetProperty("key").GetString());

    private static Task<Answer> TryCreateAsync(OrganizationClient client, string code) =>
        client.PostAsync("asset-categories", new { code, name = code });

    private static async Task<Answer> CreateAsync(OrganizationClient client, string code)
    {
        var created = await TryCreateAsync(client, code);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created;
    }

    private static Task<Answer> ReplaceAsync(OrganizationClient client, Answer category, params object[] attributes) =>
        client.PutAsync($"asset-categories/{category.Id}/attributes", new { version = category.Version, attributes });

    private static Task<Answer> SwitchAsync(OrganizationClient client, Answer category, string action) =>
        client.PostAsync($"asset-categories/{category.Id}/{action}", new { version = category.Version });

    private static Task<object?> StoreValueAsync(TestOrganization organization, Guid definition) => organization.ExecuteAsync(
        """
        WITH asset AS (
            INSERT INTO org.assets (tenant_id, id, facility_id, category_id, code, name, criticality, operating_status,
                is_active, created_at, version)
            SELECT $1, gen_random_uuid(), $3, category_id, 'A', 'A', 'Low', 'NotTracked', true, now(), 1
            FROM org.asset_attribute_definitions WHERE id = $2 RETURNING id)
        INSERT INTO org.asset_attribute_values (tenant_id, asset_id, definition_id, value)
        SELECT $1, asset.id, $2, '5' FROM asset
        """, organization.Id, definition, organization.FacilityId);

    private static Task<object?> CountValuesAsync(TestOrganization organization) => organization.ExecuteAsync(
        "SELECT count(*) FROM org.asset_attribute_values WHERE tenant_id = $1", organization.Id);
}
