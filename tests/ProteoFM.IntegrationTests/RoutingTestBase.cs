using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization whose requests go through routing rules.</summary>
public abstract class RoutingTestBase(DatabaseFixture database) : CatalogTestBase(database)
{
    private Guid? assetCategory;

    /// <summary>A rule that the tests describe with as few words as possible.</summary>
    protected static object Rule(
        object conditions, Guid? team = null, Guid? assignee = null, Guid? department = null, int order = 1,
        int? estimate = null, object[]? approvers = null, Guid? id = null, string name = "Rule") => new
        {
            id = id ?? Guid.NewGuid(),
            name,
            order,
            conditions,
            result = new
            {
                target = new { assigneeId = assignee, teamId = team, departmentId = department },
                estimateMinutes = estimate,
                approvers,
            },
        };

    protected static object Approver(Guid member, int? minutes = null) => new { approverId = member, allowedMinutes = minutes };

    protected async Task<Answer> SaveRulesAsync(params object[] rules) => await Admin.PutAsync(
        "request-routing", new { rules, version = await RoutingVersionAsync() });

    protected async Task<Answer> PublishAsync() =>
        await Admin.PostAsync("request-routing/publish", new { version = await RoutingVersionAsync() });

    protected async Task PublishRulesAsync(params object[] rules)
    {
        var saved = await SaveRulesAsync(rules);
        Assert.True(saved.Status == HttpStatusCode.OK, $"{saved.Status} {saved.Body}");
        var published = await PublishAsync();
        Assert.True(published.Status == HttpStatusCode.OK, $"{published.Status} {published.Body}");
    }

    protected async Task<int> RoutingVersionAsync() =>
        (await Admin.ReadAsync("request-routing")).GetProperty("version").GetInt32();

    protected async Task<Guid> AddAssetAsync(string code, Guid? facility = null)
    {
        assetCategory ??= (await Admin.PostAsync("asset-categories", new { code = "POS", name = "Terminals" })).Id;
        var created = await Admin.PostAsync("assets", new
        {
            code,
            name = $"Terminal {code}",
            categoryId = assetCategory,
            facilityId = facility ?? Organization.FacilityId,
            criticality = "Low",
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Id;
    }

    protected async Task<Guid> AddDepartmentAsync(string code, params Guid[] members)
    {
        var id = (await Admin.PostAsync("departments", new { code, name = $"Department {code}" })).Id;
        foreach (var member in members)
        {
            await Organization.ExecuteAsync(
                "INSERT INTO org.department_members (tenant_id, department_id, membership_id) VALUES ($1, $2, $3)",
                Organization.Id, id, member);
        }

        return id;
    }

    /// <summary>A request without a form, for one asset or for the facility.</summary>
    protected Task<Answer> SendAsync(
        OrganizationClient person, Guid? asset = null, Guid? category = null, string? key = null, Guid? facility = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync("requests", new
        {
            facilityId = facility ?? Organization.FacilityId,
            assetId = asset,
            categoryId = category ?? Category,
            title = "Terminal is dark",
            description = "At the first till.",
        }, key);
    }

    /// <summary>The rule that decided about a request, or null.</summary>
    protected async Task<Guid?> RuleOfAsync(Guid request) => (Guid?)await Organization.ExecuteAsync(
        "SELECT rule_id FROM org.request_routes WHERE work_order_id = $1", request);
}
