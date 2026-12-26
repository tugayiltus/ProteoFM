using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class FieldRuleSetTests(DatabaseFixture database) : FieldRuleTestBase(database)
{
    [Fact]
    public async Task ADraftIsSavedPublishedAndKeptInTheHistory()
    {
        var empty = await Admin.ReadAsync(Rules);
        Assert.Equal(0, empty.GetProperty("version").GetInt32());
        Assert.Empty(empty.GetProperty("conditions").EnumerateArray());

        await RuleAsync(Reading(First, "Start"));
        await RuleAsync(Reading(First, "Start"), Reading(Second, "Start", "Permit"));

        var rules = await Admin.ReadAsync(Rules);
        Assert.Equal(2, rules.GetProperty("publishedNumber").GetInt32());
        Assert.Equal(
            [2, 1],
            ItemsOf(await Admin.ReadAsync($"{Rules}/versions")).Select(row => row.GetProperty("number").GetInt32()));
        var first = await Admin.ReadAsync($"{Rules}/versions/1");
        Assert.Equal(First, Assert.Single(first.GetProperty("conditions").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(NotFound, (await Admin.GetAsync($"{Rules}/versions/3")).Refusal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"work-types/{Guid.NewGuid()}/field-rules")).Refusal);
    }

    [Fact]
    public async Task ADraftWithFaultsIsKeptButNotPublished()
    {
        var saved = await SaveRulesAsync(
            Condition(First, "Create", "LivePicture"),
            new { id = Second, stage = "Start", kind = "AllowedGroups", teamIds = new[] { Guid.NewGuid() } });

        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.Equal(["WrongStage", "UnknownTarget"], FaultsOf(saved.Body));
        Assert.Equal((HttpStatusCode.Conflict, "field_rule.has_faults"), (await PublishRulesAsync()).Refusal);
    }

    [Fact]
    public async Task AnInactiveTeamIsAFault()
    {
        var team = await CreateTeamAsync(Technician.Member);
        var rule = new { id = First, stage = "Start", kind = "AllowedGroups", teamIds = new[] { team } };
        Assert.Empty(FaultsOf((await SaveRulesAsync(rule)).Body));

        await Organization.ExecuteAsync("UPDATE org.teams SET is_active = false WHERE id = $1", team);

        Assert.Equal(["UnknownTarget"], FaultsOf(await Admin.ReadAsync(Rules)));
    }

    [Fact]
    public async Task AConflictWithACategoryStopsPublishingAndNamesBoth()
    {
        var category = await Admin.PostAsync(
            "request-categories", new { name = "Damage", priority = "High", requiresPhoto = true });
        Assert.Equal(HttpStatusCode.Created, category.Status);
        await SaveRulesAsync(Condition(First, "HandIn", "LivePicture"));

        var refused = await PublishRulesAsync();

        Assert.Equal((HttpStatusCode.Conflict, "field_rule.conflicts"), refused.Refusal);
        var errors = refused.Body.GetProperty("errors");
        Assert.Equal([First.ToString()], errors.GetProperty("conditions").EnumerateArray().Select(id => id.GetString()));
        Assert.Equal(["Damage"], errors.GetProperty("categories").EnumerateArray().Select(name => name.GetString()));
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"{Rules}/versions")));

        await Admin.PostAsync($"request-categories/{category.Id}/deactivate", new { version = 1 });
        Assert.Equal(HttpStatusCode.OK, (await PublishRulesAsync()).Status);
    }

    [Fact]
    public async Task ACategoryThatChangesAfterPublishingIsNamed()
    {
        await RuleAsync(Condition(First, "HandIn", "LivePicture"));
        Assert.Equal(0, (await Admin.ReadAsync("field-rules/conflicts")).GetArrayLength());

        var category = await Admin.PostAsync(
            "request-categories", new { name = "Damage", priority = "High", requiresPhoto = true });
        var conflict = Assert.Single((await Admin.ReadAsync("field-rules/conflicts")).EnumerateArray());

        Assert.Equal(HttpStatusCode.Created, category.Status);
        Assert.Equal(WorkType, conflict.GetProperty("workTypeId").GetGuid());
        Assert.Equal(1, conflict.GetProperty("number").GetInt32());
        var fault = Assert.Single(conflict.GetProperty("faults").EnumerateArray());
        Assert.Equal(("CategoryConflict", "Damage"), (TextOf(fault, "kind"), TextOf(fault, "categoryName")));

        // A new version ends it, because only the newest one is compared.
        await RuleAsync(Condition(First, "HandIn", "Evidence"));
        Assert.Equal(0, (await Admin.ReadAsync("field-rules/conflicts")).GetArrayLength());
    }

    [Fact]
    public async Task OnlyWhoeverManagesTheListsSeesAndChangesRules()
    {
        Assert.Equal(Forbidden, (await Technician.Client.GetAsync("field-rules/conflicts")).Refusal);
        Assert.Equal(Forbidden, (await Technician.Client.GetAsync(Rules)).Refusal);
        Assert.Equal(
            Forbidden,
            (await Technician.Client.PutAsync($"{Rules}/draft", new { version = 0, conditions = Array.Empty<object>() })).Refusal);
        Assert.Equal(Forbidden, (await Technician.Client.PostAsync($"{Rules}/publish", new { version = 1 })).Refusal);
        Assert.Equal(Forbidden, (await Technician.Client.GetAsync($"{Rules}/versions")).Refusal);
    }

    [Fact]
    public async Task AnOlderVersionOfTheDraftIsRefused()
    {
        await SaveRulesAsync(Reading(First, "Start"));

        Assert.Equal(
            Outdated,
            (await Admin.PutAsync($"{Rules}/draft", new { version = 0, conditions = Array.Empty<object>() })).Refusal);
        Assert.Equal(Outdated, (await Admin.PostAsync($"{Rules}/publish", new { version = 2 })).Refusal);
    }

    [Fact]
    public async Task ABodyThatCannotBeStoredIsRefused()
    {
        var tooMany = Enumerable.Range(0, 51).Select(_ => Reading(Guid.NewGuid(), "Start")).ToArray();

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await SaveRulesAsync(tooMany)).Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (await SaveRulesAsync(null!, null!)).Refusal);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"), (await SaveRulesAsync(Reading(First, "Start", "a\0b"))).Refusal);
    }

    [Fact]
    public async Task WorkKeepsItsVersion()
    {
        var free = await GivenWorkAsync();
        await RuleAsync(Reading(First, "Start"));
        var bound = await GivenWorkAsync();
        await RuleAsync(new { id = Second, stage = "Start", kind = "VideoWatched", subject = "Lockout film" });
        var later = await GivenWorkAsync();

        Assert.Equal(HttpStatusCode.OK, (await StartAsync(free)).Status);
        Assert.Equal(Unmet("document_required"), (await StartAsync(bound)).Refusal);
        Assert.Equal(Unmet("video_required"), (await StartAsync(later)).Refusal);
    }

    [Fact]
    public async Task WorkGetsTheRulesOfItsNewTypeUntilItStarts()
    {
        var work = await GivenWorkAsync();
        await RuleAsync(Reading(First, "HandIn"));
        var started = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(started)).Status);
        var other = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'preventive'", Organization.Id))!;

        foreach (var id in new[] { work, started })
        {
            var changed = await Admin.PutAsync($"work-orders/{id}", new
            {
                version = await WorkVersionAsync(id),
                workTypeId = other,
                priority = "Medium",
                title = "Pump leaks",
                description = "Water below the pump.",
            });
            Assert.True(changed.Status == HttpStatusCode.OK, $"change: {changed.Status} {changed.Body}");
        }

        Assert.Empty(ConditionsIn(await Technician.Client.ReadAsync(ConditionsOf(work))));
        Assert.Single(ConditionsIn(await Technician.Client.ReadAsync(ConditionsOf(started))));
    }

    private static IReadOnlyList<JsonElement> ConditionsIn(JsonElement list) =>
        [.. list.EnumerateArray()];
}
