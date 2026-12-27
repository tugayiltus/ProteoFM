using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Translations;

namespace ProteoFM.IntegrationTests;

/// <summary>What never leaves without a permission, and what counts only after a person approved it (ADR-0070).</summary>
[Collection(nameof(RunsAlone))]
public sealed class TranslationSafetyTests(DatabaseFixture database, MailFixture mail)
    : TranslationTestBase(database, mail), IClassFixture<MailFixture>
{
    private const string Review = "translations/review";
    private static readonly (HttpStatusCode, string) SourceChanged = (HttpStatusCode.Conflict, "translation.source_changed");

    [Fact]
    public async Task ASensitiveCategoryIsSentOnlyWithThePermission()
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var request = await RequestAsync(requester);
        var category = (Guid)(await Organization.ExecuteAsync(
            "SELECT category_id FROM org.work_orders WHERE id = $1", request))!;
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync())).Status);

        await AssertIsKeptThenSentAsync(requester, request);
    }

    [Fact]
    public async Task AnIncidentIsSentOnlyWithThePermission()
    {
        await TurnOnAsync();
        var work = await SaveWorkAsync(("workTypeId", await TypeAsync("safety_incident")));

        await AssertIsKeptThenSentAsync(Admin, work);
    }

    [Fact]
    public async Task WorkThatALimitHidesIsSentOnlyWithThePermission()
    {
        await TurnOnAsync();
        var work = await CreateWorkAsync();
        Assert.Null(CodeOf(await ReadOneAsync(Admin, "Work", work)));
        await LimitToAsync((await SignInAsync("tech", Role.Technician)).Member, "inspection");

        await DeliverAsync();
        Assert.Empty(Provider.Calls);
        await AssertIsKeptThenSentAsync(Admin, work);
    }

    [Fact]
    public async Task AnInstructionOfASensitiveCategoryIsSentOnlyWithThePermission()
    {
        await TurnOnAsync();
        var (_, instruction) = await InstructionAsync();
        await PutIntoSensitiveCategoryAsync("procedure_version_id", instruction);

        await AssertInstructionIsKeptThenSentAsync(instruction);
    }

    [Fact]
    public async Task AnInstructionThatBecomesSensitiveWhileItWaitsIsNotSent()
    {
        await TurnOnAsync();
        var (_, instruction) = await InstructionAsync();
        Assert.All(await ReadAsync(Admin, "Instruction", instruction), part => Assert.Null(CodeOf(part)));
        Assert.Equal(4, await CountAsync());
        await PutIntoSensitiveCategoryAsync("procedure_version_id", instruction);

        await DeliverAsync();

        Assert.Empty(Provider.Calls);
        Assert.Equal(0, await CountAsync());
    }

    [Theory]
    [InlineData("UPDATE org.work_order_templates SET work_type_id = $2 WHERE procedure_id = $1")]
    [InlineData("UPDATE org.work_orders SET work_type_id = $2 FROM org.procedure_versions v "
        + "WHERE v.id = procedure_version_id AND v.procedure_id = $1")]
    [InlineData("UPDATE org.procedures SET work_type_id = $2 WHERE id = $1")]
    public async Task EachUseForAnIncidentKeepsTheInstruction(string change)
    {
        await TurnOnAsync();
        var (_, instruction) = await InstructionAsync();
        var procedure = await ProcedureOfAsync(instruction);
        await SaveTemplateAsync("Weekly round", ("procedureId", procedure));
        await Organization.ExecuteAsync(change, procedure, await TypeAsync("safety_incident"));

        await AssertInstructionIsKeptThenSentAsync(instruction);
    }

    [Fact]
    public async Task ALastControlIsAsSensitiveAsTheWorkThatAsksForIt()
    {
        await TurnOnAsync();
        var (_, instruction) = await InstructionAsync();
        var control = await PublishedAsync("Is the cover closed?");
        await Organization.ExecuteAsync(
            "UPDATE org.procedure_versions SET definition = definition || jsonb_build_object('lastControlProcedureId', $2::text) "
            + "WHERE id = $1", instruction, control.ToString());
        await Organization.ExecuteAsync(
            "UPDATE org.procedures SET work_type_id = $2 WHERE id = $1",
            await ProcedureOfAsync(instruction), await TypeAsync("safety_incident"));

        await AssertInstructionIsKeptThenSentAsync((Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.procedure_versions WHERE procedure_id = $1", control))!);
    }

    [Fact]
    public async Task ATemplateOfSensitiveWorkIsSentOnlyWithThePermission()
    {
        await TurnOnAsync();
        var template = (await SaveTemplateAsync("Weekly round")).Id;
        var work = await CreateWorkAsync();
        await Organization.ExecuteAsync("UPDATE org.work_orders SET template_id = $2 WHERE id = $1", work, template);
        await PutIntoSensitiveCategoryAsync("template_id", template);

        var kept = await TranslateAsync(Admin, "Template", template);

        Assert.Equal(("Original", "translation.sensitive"), (State(kept), CodeOf(kept)));
        Assert.Empty(Provider.Calls);
    }

    [Fact]
    public async Task AWithdrawnPermissionHidesTheStoredTranslation()
    {
        await TurnOnAsync(("sendsSensitive", true));
        var work = await SaveWorkAsync(("workTypeId", await TypeAsync("safety_incident")));
        Assert.Equal("Machine", State(await TranslateAsync(Admin, "Work", work)));

        await TurnOnAsync(("sendsSensitive", false));

        Assert.Equal("translation.sensitive", CodeOf(await ReadOneAsync(Admin, "Work", work)));
    }

    [Fact]
    public async Task ThePublishedFormNamesTheInstructionThatIsTranslated()
    {
        await TurnOnAsync();
        var (tech, instruction) = await InstructionAsync();
        var work = await Organization.ExecuteAsync(
            "SELECT id FROM org.work_orders WHERE tenant_id = $1 AND procedure_version_id = $2", Organization.Id, instruction);
        var procedure = await Organization.ExecuteAsync(
            "SELECT procedure_id FROM org.procedure_versions WHERE tenant_id = $1 AND id = $2", Organization.Id, instruction);

        var inWork = (await tech.ReadAsync($"work-orders/{work}/procedure")).GetProperty("versionId").GetGuid();
        var inEditor = (await Admin.ReadAsync($"procedures/{procedure}/versions/1")).GetProperty("versionId").GetGuid();

        Assert.Equal((instruction, instruction), (inWork, inEditor));
        Assert.NotEmpty(await ReadAsync(tech, "Instruction", inWork));
    }

    [Fact]
    public async Task ASafetyInstructionCountsOnlyAfterAPersonApprovedIt()
    {
        await TurnOnAsync();
        var (tech, instruction) = await InstructionAsync();
        await ReadAsync(tech, "Instruction", instruction);
        await DeliverAsync();

        // The reader sees the original and learns that the translation waits for a person.
        var parts = await ReadAsync(tech, "Instruction", instruction);
        Assert.Equal(4, parts.Count);
        Assert.All(parts, part => Assert.Equal(("Waiting", "translation.not_approved"), (State(part), CodeOf(part))));
        Assert.All(parts, part => Assert.Equal(JsonValueKind.Object, part.GetProperty("original").ValueKind));
        Assert.All(parts, part => Assert.False(HasTexts(part)));
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await tech.PostAsync(
            $"translations/{IdOf(parts[0])}/approve", Approval(parts[0]))).Refusal);
        Assert.Equal("translation.not_approved", await CheckAsync(instruction, "en"));

        var open = await ReviewsAsync();
        Assert.Equal(4, open.Count);
        foreach (var part in open.Skip(1))
        {
            Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(part)).Status);
        }

        // One part is enough to stop it.
        Assert.Equal("translation.not_approved", await CheckAsync(instruction, "en"));
        Assert.Equal("Reviewed", State((await ApproveAsync(open[0])).Body));
        Assert.Null(await CheckAsync(instruction, "en"));
        Assert.Empty(await ReviewsAsync());
        Assert.All(await ReadAsync(tech, "Instruction", instruction), part => Assert.Equal("Reviewed", State(part)));
    }

    [Fact]
    public async Task TheOriginalNeedsNoApproval()
    {
        var (_, instruction) = await InstructionAsync();
        Assert.Null(await CheckAsync(instruction, "en"));
        await TurnOnAsync();

        Assert.Null(await CheckAsync(instruction, "tr"));
        Assert.Null(await CheckAsync(instruction, "fr"));
        Assert.Equal("translation.not_approved", await CheckAsync(instruction, "en"));
    }

    [Fact]
    public async Task AnApprovalIsForExactlyOneSourceVersion()
    {
        await TurnOnAsync(("needsReview", true));
        var work = await CreateWorkAsync();
        var waiting = await TranslateAsync(Admin, "Work", work);
        Assert.Equal(("Waiting", "translation.not_approved"), (State(waiting), CodeOf(waiting)));
        var seen = Assert.Single(await ReviewsAsync());
        Assert.Equal("In English: Pump leaks", Field(seen, "texts", "title"));

        var path = $"translations/{IdOf(seen)}/approve";
        var version = seen.GetProperty("version").GetInt32();
        Assert.Equal(SourceChanged, (await Admin.PostAsync(path, new { version, sourceVersion = "00" })).Refusal);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = 'Fan is loud' WHERE id = $1", work);
        Assert.Equal(SourceChanged, (await ApproveAsync(seen)).Refusal);
        Assert.Empty(await ReviewsAsync());
    }

    [Fact]
    public async Task AReviewerCorrectsTheWordsButNotTheNumbers()
    {
        await TurnOnAsync(("needsReview", true));
        Provider.Answer = _ => "Nothing is left.";
        var work = await SaveWorkAsync(("title", "Pompa 5 bar"));
        await Organization.ExecuteAsync("UPDATE org.work_orders SET description = '' WHERE id = $1", work);
        await TranslateAsync(Admin, "Work", work);
        var failed = Assert.Single(await ReviewsAsync());
        Assert.Equal("Failed", State(failed));

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await ApproveAsync(failed)).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "translation.changed_terms"), (await ApproveAsync(failed, "Pump at 6 bar")).Refusal);
        Assert.Equal(HttpStatusCode.BadRequest, (await ApproveAsync(failed, " ")).Status);
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(failed, "Pump at 5 bar")).Status);

        var read = await ReadOneAsync(Admin, "Work", work);
        Assert.Equal(("Reviewed", "Pump at 5 bar"), (State(read), Field(read, "texts", "title")));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'translation.approved'",
            Organization.Id));
    }

    [Fact]
    public async Task RemovedSamplesLeaveNoTranslation()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
        await TurnOnAsync();
        var sample = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_orders WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id DESC LIMIT 1",
            Organization.Id))!;
        await ReadAsync(Admin, "Work", sample);
        Assert.Equal(1, await CountAsync());

        Assert.Equal(HttpStatusCode.OK, (await Admin.DeleteAsync("samples")).Status);

        Assert.Equal(0, await CountAsync());
    }

    private async Task AssertIsKeptThenSentAsync(OrganizationClient person, Guid work)
    {
        var kept = await TranslateAsync(person, "Work", work);
        Assert.Equal(("Original", "translation.sensitive"), (State(kept), CodeOf(kept)));
        Assert.Empty(Provider.Calls);

        await TurnOnAsync(("sendsSensitive", true));

        Assert.Equal("Machine", State(await TranslateAsync(person, "Work", work)));
        Assert.Single(Provider.Calls);
    }

    private async Task AssertInstructionIsKeptThenSentAsync(Guid instruction)
    {
        await ReadAsync(Admin, "Instruction", instruction);
        await DeliverAsync();
        Assert.Empty(Provider.Calls);
        Assert.All(
            await ReadAsync(Admin, "Instruction", instruction),
            part => Assert.Equal(("Original", "translation.sensitive"), (State(part), CodeOf(part))));

        await TurnOnAsync(("sendsSensitive", true));
        await ReadAsync(Admin, "Instruction", instruction);
        await DeliverAsync();
        Assert.Equal(4, Provider.Calls.Count);
    }

    /// <summary>Moves the work with this procedure or template into a category that only its teams see.</summary>
    private async Task PutIntoSensitiveCategoryAsync(string column, Guid id)
    {
        var request = await RequestAsync((await SignInAsync("requester", Role.Requester)).Client);
        var category = (Guid)(await Organization.ExecuteAsync(
            "SELECT category_id FROM org.work_orders WHERE id = $1", request))!;
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync())).Status);
        await Organization.ExecuteAsync($"UPDATE org.work_orders SET category_id = $2 WHERE {column} = $1", id, category);
    }

    private async Task<Guid> ProcedureOfAsync(Guid instruction) => (Guid)(await Organization.ExecuteAsync(
        "SELECT procedure_id FROM org.procedure_versions WHERE id = $1", instruction))!;

    /// <summary>A technician with work, and the version of the procedure that belongs to it.</summary>
    private async Task<(OrganizationClient Tech, Guid Instruction)> InstructionAsync()
    {
        var procedure = await PublishedAsync();
        var tech = await SignInAsync("tech", Role.Technician);
        var work = await SaveWorkAsync(("procedureId", procedure), ("assignment", new { assigneeId = tech.Member }));
        return (tech.Client, (Guid)(await Organization.ExecuteAsync(
            "SELECT procedure_version_id FROM org.work_orders WHERE id = $1", work))!);
    }

    /// <summary>Calls the check as a step that rests on the text does. No step does it yet.</summary>
    private async Task<string?> CheckAsync(Guid instruction, string language)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var translations = scope.ServiceProvider.GetRequiredService<TranslationService>();
        try
        {
            return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync<string?>(
                new TenantScope(Organization.Id, null), async token =>
                {
                    await translations.RequireApprovedTranslationAsync(TranslationKind.Instruction, instruction, language, token);
                    return null;
                }, Token);
        }
        catch (RejectedException refused)
        {
            return refused.Code;
        }
    }

    private async Task<Guid> TypeAsync(string key) => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = $2", Organization.Id, key))!;

    private async Task<IReadOnlyList<JsonElement>> ReviewsAsync() => [.. (await Admin.ReadAsync(Review)).EnumerateArray()];

    private Task<Answer> ApproveAsync(JsonElement item, string? title = null) =>
        Admin.PostAsync($"translations/{IdOf(item)}/approve", Approval(item, title));

    private static object Approval(JsonElement item, string? title = null) => new
    {
        version = item.GetProperty("version").GetInt32(),
        sourceVersion = TextOf(item, "sourceVersion"),
        texts = title is null ? null : new { title },
    };

    private static Guid IdOf(JsonElement item) => item.GetProperty("translationId").GetGuid();

    private static string? CodeOf(JsonElement item) =>
        item.TryGetProperty("code", out var code) ? code.GetString() : null;

    private static bool HasTexts(JsonElement item) =>
        item.TryGetProperty("texts", out var texts) && texts.ValueKind == JsonValueKind.Object;
}
