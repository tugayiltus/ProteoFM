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

    /// <summary>A request whose rule names these approvers.</summary>
    protected async Task<Guid> SendForAsync(params object[] approvers)
    {
        await PublishRulesAsync(Rule(new { categoryId = Category }, await CreateTeamAsync(), approvers: approvers));
        var sent = await SendAsync(Requester.Client);
        Assert.True(sent.Status == HttpStatusCode.Created, $"{sent.Status} {sent.Body}");
        return sent.Id;
    }

    /// <summary>The step of a request, also one that is still closed.</summary>
    protected async Task<Guid> ApprovalStepAsync(Guid request, int position) => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.request_approval_steps WHERE work_order_id = $1 AND position = $2", request, position))!;

    /// <summary>Decides one step, or passes it on, with the present version of the request.</summary>
    protected async Task<Answer> DecideStepAsync(
        OrganizationClient person, Guid request, int position, string action, Guid? to = null, int? version = null,
        string? reason = "Checked")
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PostAsync(
            $"work-orders/{request}/approval-steps/{await ApprovalStepAsync(request, position)}/{action}",
            new { version = version ?? await VersionOfRequestAsync(request), reason, approverId = to });
    }

    /// <summary>The last approval. Without a team the target of the rule counts.</summary>
    protected async Task<Answer> ApproveAsync(OrganizationClient person, Guid request, Guid? team = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PostAsync($"work-orders/{request}/approve", new
        {
            version = await VersionOfRequestAsync(request),
            priority = "Medium",
            workTypeId = WorkType,
            assignment = new { assigneeId = (Guid?)null, teamId = team, departmentId = (Guid?)null },
        });
    }

    protected async Task<int> VersionOfRequestAsync(Guid request) => (int)(await Organization.ExecuteAsync(
        "SELECT version FROM org.work_orders WHERE id = $1", request))!;

    /// <summary>Takes the right to decide in the present facility from a member, who keeps it in another one.</summary>
    protected Task MoveRightAsync(Guid member, Guid facility) => Organization.ExecuteAsync(
        "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", facility, member);

    /// <summary>How often somebody was asked for a step.</summary>
    protected Task<long> CountQuestionsAsync(Guid step, Guid member) => CountEventsAsync("step", step, member);

    /// <summary>How often a person is among those whom an event about a step names.</summary>
    protected async Task<long> CountEventsAsync(string name, Guid step, Guid member) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM platform.outbox o JOIN identity.memberships m ON m.id = $2 WHERE o.tenant_id = $1 "
        + "AND starts_with(o.payload::jsonb ->> 'eventKey', $3) "
        + "AND o.payload::jsonb -> 'targets' @> jsonb_build_array(jsonb_build_object('userId', m.user_id))",
        Organization.Id, member, $"{name}:{step}:"))!;
}
