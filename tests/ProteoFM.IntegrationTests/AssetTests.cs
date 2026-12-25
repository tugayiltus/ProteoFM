using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class AssetTests(DatabaseFixture database) : IDisposable
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task AnAssetKeepsWhatWasEntered()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP", "power");
        var power = Definition(category);

        var created = await client.PostAsync("assets", new
        {
            code = "P-1",
            name = "Feed pump",
            categoryId = category.Id,
            facilityId = organization.FacilityId,
            brand = "Acme",
            model = "X2",
            serialNumber = "SN-9",
            criticality = "High",
            installedOn = "2026-01-31",
            warrantyStartsOn = "2026-02-01",
            warrantyEndsOn = "2028-02-29",
            attributes = new[] { new { definitionId = power, value = "5.5", unit = "kW" } },
        });

        Assert.Equal(HttpStatusCode.Created, created.Status);
        var read = await client.ReadAsync($"assets/{created.Id}");
        Assert.Equal("Feed pump", Text(read, "name"));
        Assert.Equal("SN-9", Text(read, "serialNumber"));
        Assert.Equal("High", Text(read, "criticality"));
        Assert.Equal("NotTracked", Text(read, "operatingStatus"));
        Assert.Equal("2026-01-31", Text(read, "installedOn"));
        Assert.Equal("2028-02-29", Text(read, "warrantyEndsOn"));
        Assert.Equal("5.5", Text(Assert.Single(read.GetProperty("attributes").EnumerateArray()), "value"));
    }

    [Fact]
    public async Task ACodeIsUsedOnceInAnOrganization()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        await CreateAsync(client, organization, category, "P-1");

        var second = await TryCreateAsync(client, organization, category, "P-1");

        Assert.Equal((HttpStatusCode.Conflict, "asset.code_taken"), second.Refusal);
    }

    [Fact]
    public async Task AWarrantyCannotEndBeforeItStarts()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");

        var reversed = await client.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = organization.FacilityId,
            criticality = "Low",
            warrantyStartsOn = "2026-02-02",
            warrantyEndsOn = "2026-02-01",
        });

        Assert.Equal(HttpStatusCode.BadRequest, reversed.Status);
        Assert.Equal(
            "asset.warranty_range",
            reversed.Body.GetProperty("errors").GetProperty("warrantyEndsOn")[0].GetString());
    }

    [Fact]
    public async Task TheTreeOfAssetsHasNoCycleAndStaysInOneFacility()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        var top = await CreateAsync(client, organization, category, "TOP");
        var middle = await CreateAsync(client, organization, category, "MIDDLE", top.Id);
        var bottom = await CreateAsync(client, organization, category, "BOTTOM", middle.Id);
        var west = await client.AddFacilityAsync("WEST");

        var cycle = await UpdateAsync(client, top, category, parentId: bottom.Id);
        var itself = await UpdateAsync(client, top, category, parentId: top.Id);
        var elsewhere = await client.PostAsync("assets", new
        {
            code = "W-1",
            name = "West",
            categoryId = category.Id,
            facilityId = west,
            criticality = "Low",
            parentId = top.Id,
        });
        var children = await client.ReadAsync($"assets/{top.Id}/children");

        Assert.Equal(["parentId"], cycle.Fields);
        Assert.Equal(["parentId"], itself.Fields);
        Assert.Equal(["parentId"], elsewhere.Fields);
        Assert.Equal(middle.Id, Assert.Single(children.EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task PeopleOfAnAssetWorkInItsFacility()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        var west = await client.AddFacilityAsync("WEST");
        var person = await client.AddMemberAsync("person", Role.Technician);
        await client.PutAsync(
            $"members/{person}/roles", new { version = 1, grants = new[] { new { role = "Technician", facilityId = west } } });

        foreach (var field in new[] { "responsibleId", "maintainerId", "inspectorId" })
        {
            var refused = await client.PostAsync("assets", new Dictionary<string, object>
            {
                ["code"] = field,
                ["name"] = "Pump",
                ["categoryId"] = category.Id,
                ["facilityId"] = organization.FacilityId,
                ["criticality"] = "Low",
                [field] = person,
            });

            Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
            Assert.Equal("asset.person_scope", refused.Body.GetProperty("errors").GetProperty(field)[0].GetString());
        }
    }

    [Fact]
    public async Task AnotherCategoryKeepsTheValuesOfTheFirst()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var pump = await CategoryAsync(client, "PUMP", "power");
        var fan = await CategoryAsync(client, "FAN", "airflow");
        var created = await client.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = pump.Id,
            facilityId = organization.FacilityId,
            criticality = "Low",
            attributes = new[] { new { definitionId = Definition(pump), value = "5", unit = "kW" } },
        });

        var moved = await UpdateAsync(client, created, fan);

        Assert.Equal(HttpStatusCode.OK, moved.Status);
        Assert.Empty(moved.Body.GetProperty("attributes").EnumerateArray());
        var kept = Assert.Single(moved.Body.GetProperty("otherAttributes").EnumerateArray());
        Assert.Equal(Definition(pump), kept.GetProperty("definitionId").GetGuid());
        Assert.Equal("5", Text(kept, "value"));
        var back = await UpdateAsync(client, moved, pump, attributes: [new { definitionId = Definition(pump), value = "5", unit = "kW" }]);
        Assert.Single(back.Body.GetProperty("attributes").EnumerateArray());
        Assert.Empty(back.Body.GetProperty("otherAttributes").EnumerateArray());
    }

    [Fact]
    public async Task AValueFitsItsAttributeAndAMissingOneIsRemoved()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP", "power");
        var power = Definition(category);
        var asset = await CreateAsync(client, organization, category, "P-1");

        var wrong = await UpdateAsync(client, asset, category, attributes: [new { definitionId = power, value = "much", unit = "kW" }]);
        var stored = await UpdateAsync(client, asset, category, attributes: [new { definitionId = power, value = "5", unit = "kW" }]);
        var emptied = await UpdateAsync(client, stored, category);

        Assert.Equal(HttpStatusCode.BadRequest, wrong.Status);
        Assert.Equal([$"attributes.{power}"], wrong.Fields);
        Assert.Single(stored.Body.GetProperty("attributes").EnumerateArray());
        Assert.Empty(emptied.Body.GetProperty("attributes").EnumerateArray());
        Assert.Empty(emptied.Body.GetProperty("otherAttributes").EnumerateArray());
    }

    [Fact]
    public async Task ACopyNeedsItsOwnCodeAndStartsItsOwnHistory()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        var original = await CreateAsync(client, organization, category, "P-1");
        await SetStatusAsync(client, original, "Down");

        var same = await TryCreateAsync(client, organization, category, "P-1", copyOf: original.Id);
        var copy = await TryCreateAsync(client, organization, category, "P-2", copyOf: original.Id);
        var unknown = await TryCreateAsync(client, organization, category, "P-3", copyOf: Guid.NewGuid());

        Assert.Equal((HttpStatusCode.Conflict, "asset.code_taken"), same.Refusal);
        Assert.Equal(HttpStatusCode.Created, copy.Status);
        Assert.Equal("NotTracked", Text(copy.Body, "operatingStatus"));
        Assert.Equal(["copyOf"], unknown.Fields);
        var history = await client.ReadAsync($"assets/{copy.Id}/history");
        Assert.Equal("asset.created", Text(Assert.Single(history.GetProperty("items").EnumerateArray()), "action"));
    }

    [Fact]
    public async Task AChangeNeedsTheCurrentVersionAndStandsInTheHistory()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        var asset = await CreateAsync(client, organization, category, "P-1");

        var down = await SetStatusAsync(client, asset, "Down");
        var stale = await SetStatusAsync(client, asset, "Running");
        var closed = await client.PostAsync($"assets/{asset.Id}/deactivate", new { version = down.Version });
        var history = await client.ReadAsync($"assets/{asset.Id}/history");

        Assert.Equal("Down", Text(down.Body, "operatingStatus"));
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.False(closed.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal(
            ["asset.deactivated", "asset.status_changed", "asset.created"],
            history.GetProperty("items").EnumerateArray().Select(item => Text(item, "action")));
    }

    [Fact]
    public async Task AnAssetWithActivePartsStaysActive()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        var top = await CreateAsync(client, organization, category, "TOP");
        await CreateAsync(client, organization, category, "PART", top.Id);

        var refused = await client.PostAsync($"assets/{top.Id}/deactivate", new { version = top.Version });

        Assert.Equal((HttpStatusCode.Conflict, "asset.has_children"), refused.Refusal);
    }

    [Fact]
    public async Task TheStatusOfAnAssetOutOfUseStays()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        var asset = await CreateAsync(client, organization, category, "P-1");
        var closed = await client.PostAsync($"assets/{asset.Id}/deactivate", new { version = asset.Version });

        var refused = await SetStatusAsync(client, closed, "Down");

        Assert.Equal((HttpStatusCode.Conflict, "asset.inactive"), refused.Refusal);
    }

    [Fact]
    public async Task DeactivatingALocationTellsHowManyAssetsAreThere()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var category = await CategoryAsync(client, "PUMP");
        var building = await LocationAsync(client, "Building", organization.FacilityId, "B1");
        var floor = await LocationAsync(client, "Floor", building, "F1");
        await CreateAsync(client, organization, category, "SITE");
        await CreateAsync(client, organization, category, "TOWER", locationId: building);
        await CreateAsync(client, organization, category, "GROUND", locationId: floor);
        var old = await CreateAsync(client, organization, category, "OLD", locationId: floor);
        await client.PostAsync($"assets/{old.Id}/deactivate", new { version = old.Version });

        Assert.Equal(1, await ActiveAssetsAsync(client, floor));
        Assert.Equal(2, await ActiveAssetsAsync(client, building));
        Assert.Equal(3, await ActiveAssetsAsync(client, organization.FacilityId));
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static async Task<int> ActiveAssetsAsync(OrganizationClient client, Guid locationId) =>
        (await client.ReadAsync($"locations/{locationId}/deactivation-impact")).GetProperty("activeAssets").GetInt32();

    private static async Task<Guid> LocationAsync(OrganizationClient client, string kind, Guid parentId, string code) =>
        (await client.PostAsync("locations", new { kind, parentId, code, name = code })).Id;

    private static string? Text(JsonElement item, string name) => item.GetProperty(name).GetString();

    private static Guid Definition(Answer category) =>
        category.Body.GetProperty("attributes")[0].GetProperty("id").GetGuid();

    private static async Task<Answer> CategoryAsync(OrganizationClient client, string code, params string[] numbers)
    {
        var created = await client.PostAsync("asset-categories", new { code, name = code });
        var attributes = numbers.Select(key => new { key, group = "Physical", label = key, type = "Number", unit = "kW" });
        return await client.PutAsync(
            $"asset-categories/{created.Id}/attributes", new { version = created.Version, attributes });
    }

    private static Task<Answer> TryCreateAsync(
        OrganizationClient client, TestOrganization organization, Answer category, string code, Guid? parentId = null,
        Guid? copyOf = null, Guid? locationId = null) =>
        client.PostAsync("assets", new
        {
            code,
            name = code,
            categoryId = category.Id,
            facilityId = organization.FacilityId,
            criticality = "Low",
            parentId,
            copyOf,
            locationId,
        });

    private static async Task<Answer> CreateAsync(
        OrganizationClient client, TestOrganization organization, Answer category, string code, Guid? parentId = null,
        Guid? locationId = null)
    {
        var created = await TryCreateAsync(client, organization, category, code, parentId, locationId: locationId);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created;
    }

    private static Task<Answer> UpdateAsync(
        OrganizationClient client, Answer asset, Answer category, Guid? parentId = null, object[]? attributes = null) =>
        client.PutAsync($"assets/{asset.Id}", new
        {
            version = asset.Version,
            code = Text(asset.Body, "code"),
            name = Text(asset.Body, "name"),
            categoryId = category.Id,
            criticality = "Low",
            parentId,
            attributes = attributes ?? [],
        });

    private static Task<Answer> SetStatusAsync(OrganizationClient client, Answer asset, string status) =>
        client.PostAsync($"assets/{asset.Id}/operating-status", new { version = asset.Version, status });
}
