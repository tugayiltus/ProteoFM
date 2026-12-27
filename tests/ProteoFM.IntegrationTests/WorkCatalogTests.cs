using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class WorkCatalogTests(DatabaseFixture database) : IDisposable
{
    private static readonly string[] SystemKeys =
    [
        "calibration", "compliance", "condition_monitoring", "corrective", "downtime", "emergency", "general",
        "inspection", "order_task", "periodic", "predictive", "preventive", "project_task", "safety_incident",
        "service_request",
    ];

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    [Fact]
    public async Task ANewOrganizationHasEachSystemTypeOnce()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);

        var types = await new OrganizationClient(browser, organization).ReadAsync("work-types?pageSize=50");

        Assert.Equal(SystemKeys, Items(types).Select(type => type.GetProperty("key").GetString()).Order(StringComparer.Ordinal));
        Assert.All(Items(types), type => Assert.Equal(JsonValueKind.Null, type.GetProperty("name").ValueKind));
    }

    [Fact]
    public async Task ASystemTypeKeepsItsNameAndTheTypeOfRequestsStaysInUse()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);
        var types = Items(await client.ReadAsync("work-types?pageSize=50")).ToList();
        var request = types.Single(type => type.GetProperty("key").GetString() == "service_request");
        var inspection = types.Single(type => type.GetProperty("key").GetString() == "inspection");

        var renamed = await client.PutAsync($"work-types/{Id(inspection)}", new { version = 1, name = "Look" });
        var needed = await client.PostAsync($"work-types/{Id(request)}/deactivate", new { version = 1 });
        var stopped = await client.PostAsync($"work-types/{Id(inspection)}/deactivate", new { version = 1 });
        var again = await client.PostAsync($"work-types/{Id(inspection)}/activate", new { version = 2 });

        Assert.Equal((HttpStatusCode.Conflict, "work_type.system"), renamed.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "work_type.needed"), needed.Refusal);
        Assert.False(stopped.Body.GetProperty("isActive").GetBoolean());
        Assert.True(again.Body.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task AnOrganizationAddsAndChangesItsOwnTypes()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);

        var created = await client.PostAsync("work-types", new { name = " Cleaning " });
        var twice = await client.PostAsync("work-types", new { name = "Cleaning" });
        var empty = await client.PostAsync("work-types", new { name = " " });
        var renamed = await client.PutAsync($"work-types/{created.Id}", new { version = 1, name = "Deep cleaning" });
        var late = await client.PutAsync($"work-types/{created.Id}", new { version = 1, name = "Late" });
        var found = await client.ReadAsync("work-types?search=deep&active=true");
        var named = await client.ReadAsync("work-types?search=deep&key=inspection&key=unknown");

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal("Cleaning", created.Body.GetProperty("name").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "work_type.name_taken"), twice.Refusal);
        Assert.Equal(["name"], empty.Fields);
        Assert.Equal(2, renamed.Version);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), late.Refusal);
        Assert.Equal(created.Id, Id(Assert.Single(Items(found))));
        Assert.Equal(["inspection", null], Items(named).Select(type => type.GetProperty("key").GetString()));
    }

    [Fact]
    public async Task ARequestCategoryHasAPriority()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var browser = await api.SignInAsync(organization);
        var client = new OrganizationClient(browser, organization);

        var created = await client.PostAsync("request-categories", new { name = "Water", priority = "High" });
        var twice = await client.PostAsync("request-categories", new { name = "Water", priority = "Low" });
        var unknown = await client.PostAsync("request-categories", new { name = "Air", priority = 3 });
        var missing = await client.PostAsync("request-categories", new { name = "Air" });
        var tooLong = await client.PostAsync("request-categories", new { name = new string('a', 201), priority = "Low" });
        var changed = await client.PutAsync(
            $"request-categories/{created.Id}", new
            {
                version = 1,
                name = "Leak",
                priority = "VeryHigh",
                requiresPhoto = true,
                requiresClosureCode = false,
                leastMinutes = 5,
            });
        var stopped = await client.PostAsync($"request-categories/{created.Id}/deactivate", new { version = 2 });
        var active = await client.ReadAsync("request-categories?active=true");

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal((HttpStatusCode.Conflict, "request_category.name_taken"), twice.Refusal);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.Status);
        Assert.Equal(HttpStatusCode.BadRequest, missing.Status);
        Assert.Equal(["name"], tooLong.Fields);
        Assert.Equal("VeryHigh", changed.Body.GetProperty("priority").GetString());
        Assert.Equal(3, stopped.Version);
        Assert.Empty(Items(active));
        Assert.Equal(3L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND subject_type = 'request_category'",
            organization.Id));
    }

    [Fact]
    public async Task OnlyAnAdministratorOfTheOrganizationChangesTheCatalogs()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        await organization.AddMemberAsync("planner@example.test", Role.Planner);
        await organization.AddMemberAsync("requester@example.test", Role.Requester);
        using var administrator = await api.SignInAsync(organization);
        var category = await new OrganizationClient(administrator, organization).PostAsync(
            "request-categories", new { name = "Water", priority = "High" });
        using var plannerBrowser = await api.SignInAsync(organization, "planner@example.test");
        using var requesterBrowser = await api.SignInAsync(organization, "requester@example.test");
        var planner = new OrganizationClient(plannerBrowser, organization);
        var requester = new OrganizationClient(requesterBrowser, organization);

        Assert.Equal(category.Id, Id(Assert.Single(Items(await requester.ReadAsync("request-categories")))));
        Assert.Equal(15, (await planner.ReadAsync("work-types")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.GetAsync("work-types")).Status);
        foreach (var client in new[] { planner, requester })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("work-types", new { name = "X" })).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(
                "request-categories", new { name = "X", priority = "Low" })).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync(
                $"request-categories/{category.Id}/deactivate", new { version = 1 })).Status);
        }
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static JsonElement.ArrayEnumerator Items(JsonElement page) => page.GetProperty("items").EnumerateArray();

    private static Guid Id(JsonElement item) => item.GetProperty("id").GetGuid();
}
