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
}
