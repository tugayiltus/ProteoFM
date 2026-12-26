using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds helpers to publish what has to be true for a type of work.</summary>
public abstract class FieldRuleTestBase(DatabaseFixture database) : InspectionTestBase(database)
{
    protected static readonly Guid First = new("00000300-0000-0000-0000-000000000001");
    protected static readonly Guid Second = new("00000300-0000-0000-0000-000000000002");

    protected string Rules => $"work-types/{WorkType}/field-rules";

    protected static object Condition(Guid id, string stage, string kind) => new { id, stage, kind };

    protected static object Reading(Guid id, string stage, string subject = "Lockout") =>
        new { id, stage, kind = "DocumentRead", subject };

    protected static (HttpStatusCode, string) Unmet(string code) =>
        (HttpStatusCode.UnprocessableEntity, $"field_rule.{code}");

    protected async Task<Answer> SaveRulesAsync(params object[] conditions)
    {
        var version = (await Admin.ReadAsync(Rules)).GetProperty("version").GetInt32();
        return await Admin.PutAsync($"{Rules}/draft", new { version, conditions });
    }

    protected async Task<Answer> PublishRulesAsync()
    {
        var version = (await Admin.ReadAsync(Rules)).GetProperty("version").GetInt32();
        return await Admin.PostAsync($"{Rules}/publish", new { version });
    }

    /// <summary>Saves and publishes the conditions for the type of work of these tests.</summary>
    protected async Task RuleAsync(params object[] conditions)
    {
        var saved = await SaveRulesAsync(conditions);
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await PublishRulesAsync();
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
    }

    protected static IReadOnlyList<string?> FaultsOf(JsonElement rules) =>
        [.. rules.GetProperty("faults").EnumerateArray().Select(fault => TextOf(fault, "kind"))];

    protected static string ConditionsOf(Guid work) => $"work-orders/{work}/field-conditions";

    /// <summary>Work that is given to the technician and not started.</summary>
    protected Task<Guid> GivenWorkAsync() => SaveWorkAsync(("assignment", new { assigneeId = Technician.Member }));

    protected async Task<Answer> StartAsync(Guid work, OrganizationClient? person = null) =>
        await (person ?? Technician.Client).PostAsync(
            $"work-orders/{work}/start", new { version = await WorkVersionAsync(work) });

    protected async Task<Answer> HandInAsync(Guid work, string solution = "New seal.") =>
        await Technician.Client.PostAsync(
            $"work-orders/{work}/submit", new { version = await WorkVersionAsync(work), solution });

    protected static Task<Answer> ProveAsync(OrganizationClient person, Guid work, Guid condition, object? proof = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync($"{ConditionsOf(work)}/{condition}/proof", proof ?? new { });
    }

    /// <summary>A type of work that has no rules.</summary>
    protected async Task<Guid> OtherTypeAsync() => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'preventive'", Organization.Id))!;

    protected async Task<Answer> ChangeWorkAsync(
        OrganizationClient person, Guid work, Guid type, Guid? asset = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PutAsync($"work-orders/{work}", new
        {
            version = await WorkVersionAsync(work),
            workTypeId = type,
            assetId = asset,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
        });
    }

    protected async Task<int> WorkVersionAsync(Guid work) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", work))!;

    /// <summary>What a refusal says about each missing condition.</summary>
    protected static string? RefusalFor(Answer refused, Guid condition)
    {
        ArgumentNullException.ThrowIfNull(refused);
        return refused.Body.GetProperty("errors").GetProperty(condition.ToString()).EnumerateArray().Single().GetString();
    }
}
