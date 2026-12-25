using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class TemplateTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Templates = "work-order-templates";

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private Guid inspection;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        inspection = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection'", organization.Id))!;
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task ATemplateKeepsWhatNewWorkStartsWith()
    {
        var created = await admin.PostAsync(Templates, Template(" Filter ", estimate: 45));
        var read = await admin.ReadAsync($"{Templates}/{created.Id}");

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal("Filter", read.GetProperty("name").GetString());
        Assert.Equal("Clean the filter", read.GetProperty("title").GetString());
        Assert.Equal("Behind the door.", read.GetProperty("description").GetString());
        Assert.Equal("inspection", read.GetProperty("workType").GetProperty("key").GetString());
        Assert.Equal("High", read.GetProperty("priority").GetString());
        Assert.Equal(45, read.GetProperty("estimateMinutes").GetInt32());
        Assert.True(read.GetProperty("isActive").GetBoolean());
        Assert.Equal(1, read.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task ANameIsUsedOnceAndEveryFieldIsChecked()
    {
        var filter = await admin.PostAsync(Templates, Template("Filter"));
        var pump = await admin.PostAsync(Templates, Template("Pump"));

        var twice = await admin.PostAsync(Templates, Template("Filter"));
        var renamed = await admin.PutAsync($"{Templates}/{pump.Id}", Change(1, "Filter"));
        var wrong = await admin.PostAsync(Templates, new
        {
            name = " ",
            title = "",
            description = " ",
            workTypeId = inspection,
            priority = "Low",
            estimateMinutes = 0,
        });

        Assert.Equal(HttpStatusCode.Created, filter.Status);
        Assert.Equal((HttpStatusCode.Conflict, "work_order_template.name_taken"), twice.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "work_order_template.name_taken"), renamed.Refusal);
        Assert.Equal(["description", "estimateMinutes", "name", "title"], wrong.Fields.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AnInactiveTypeIsRefusedButATemplateThatHasItCanStillBeChanged()
    {
        var kept = await admin.PostAsync(Templates, Template("Filter"));
        await admin.PostAsync($"work-types/{inspection}/deactivate", new { version = 1 });

        var refused = await admin.PostAsync(Templates, Template("Pump"));
        var unknown = await admin.PostAsync(Templates, Template("Pump", type: Guid.NewGuid()));
        var changed = await admin.PutAsync($"{Templates}/{kept.Id}", Change(1, "Filter 2"));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), refused.Refusal);
        Assert.Equal(["workTypeId"], refused.Fields);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), unknown.Refusal);
        Assert.Equal(2, changed.Version);
        Assert.False(changed.Body.GetProperty("workType").GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task AnInactiveTemplateLeavesTheListOfActiveOnes()
    {
        var filter = await admin.PostAsync(Templates, Template("Filter"));
        await admin.PostAsync(Templates, Template("Pump"));

        var stopped = await admin.PostAsync($"{Templates}/{filter.Id}/deactivate", new { version = 1 });
        var late = await admin.PutAsync($"{Templates}/{filter.Id}", Change(1, "Late"));
        var active = await admin.ReadAsync($"{Templates}?active=true");
        var found = await admin.ReadAsync($"{Templates}?search=filt");
        var again = await admin.PostAsync($"{Templates}/{filter.Id}/activate", new { version = 2 });

        Assert.False(stopped.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), late.Refusal);
        Assert.Equal(["Pump"], Names(active));
        Assert.Equal(["Filter"], Names(found));
        Assert.True(again.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal(3, again.Version);
    }

    [Fact]
    public async Task APlannerUsesTemplatesButDoesNotWriteThem()
    {
        var filter = await admin.PostAsync(Templates, Template("Filter"));
        var planner = await SignInAsync("planner", Role.Planner);
        var technician = await SignInAsync("technician", Role.Technician);

        var seen = await planner.ReadAsync($"{Templates}?active=true");
        var one = await planner.GetAsync($"{Templates}/{filter.Id}");
        var written = await planner.PostAsync(Templates, Template("Pump"));
        var stopped = await planner.PostAsync($"{Templates}/{filter.Id}/deactivate", new { version = 1 });
        var list = await technician.GetAsync(Templates);
        var missing = await admin.GetAsync($"{Templates}/{Guid.NewGuid()}");

        Assert.Equal(["Filter"], Names(seen));
        Assert.Equal(HttpStatusCode.OK, one.Status);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), written.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), stopped.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), list.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), missing.Refusal);
    }

    private async Task<OrganizationClient> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return new OrganizationClient(await api.SignInAsync(organization, email), organization);
    }

    private static IEnumerable<string?> Names(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString());

    private object Template(string name, int? estimate = null, Guid? type = null) => new
    {
        name,
        title = " Clean the filter ",
        description = "Behind the door.",
        workTypeId = type ?? inspection,
        priority = "High",
        estimateMinutes = estimate,
    };

    private object Change(int version, string name) => new
    {
        version,
        name,
        title = "Clean the filter",
        description = "Behind the door.",
        workTypeId = inspection,
        priority = "Low",
        estimateMinutes = (int?)null,
    };
}
