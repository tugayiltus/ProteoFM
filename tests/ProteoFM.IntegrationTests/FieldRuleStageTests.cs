using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Each of the four stages refuses work whose conditions are missing, and names all of them.</summary>
public sealed class FieldRuleStageTests(DatabaseFixture database) : FieldRuleTestBase(database)
{
    [Fact]
    public async Task WithoutARuleNothingChanges()
    {
        var work = await GivenWorkAsync();

        Assert.Equal(0, (await Technician.Client.ReadAsync(ConditionsOf(work))).GetArrayLength());
        Assert.Equal(0, (await Technician.Client.ReadAsync($"field-rules/creation?workTypeId={WorkType}")).GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Fact]
    public async Task NewWorkNeedsItsDeclaration()
    {
        await RuleAsync(Reading(First, "Create"), Reading(Second, "Start"));

        var asked = await Admin.ReadAsync($"field-rules/creation?workTypeId={WorkType}");
        var refused = await Admin.PostAsync("work-orders", Work());
        var unknown = await Admin.PostAsync(
            "work-orders", Work(("proof", new { declared = new[] { Guid.NewGuid() } })));
        var created = await Admin.PostAsync("work-orders", Work(("proof", new { declared = new[] { First } })));

        Assert.Equal(First, asked.EnumerateArray().Single().GetProperty("id").GetGuid());
        Assert.Equal(Unmet("document_required"), refused.Refusal);
        Assert.Equal("field_rule.document_required", RefusalFor(refused, First));
        Assert.Equal(Unmet("document_required"), unknown.Refusal);
        Assert.Equal(HttpStatusCode.Created, created.Status);
    }

    [Fact]
    public async Task OnlyTheAllowedGroupStarts()
    {
        var team = await CreateTeamAsync();
        await RuleAsync(new { id = First, stage = "Start", kind = "AllowedGroups", teamIds = new[] { team } });
        var work = await GivenWorkAsync();

        Assert.Equal(Unmet("wrong_group"), (await StartAsync(work)).Refusal);
        await SetTeamAsync(team, Technician.Member);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    [Fact]
    public async Task OnlyTheAuthorizedPersonStarts()
    {
        var expert = await SignInAsync("expert", Role.Technician);
        await RuleAsync(new { id = First, stage = "Start", kind = "AuthorizedPerson", memberId = expert.Member });
        var work = await GivenWorkAsync();

        Assert.Equal(Unmet("wrong_person"), (await StartAsync(work)).Refusal);
        await AssignAsync(work, expert.Member);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work, expert.Client)).Status);
    }

    [Fact]
    public async Task ARefusalNamesEveryMissingCondition()
    {
        await RuleAsync(
            Reading(First, "Start"),
            new { id = Second, stage = "Start", kind = "VideoWatched", subject = "Lockout film" });
        var work = await GivenWorkAsync();

        var refused = await StartAsync(work);

        Assert.Equal("field_rule.document_required", RefusalFor(refused, First));
        Assert.Equal("field_rule.video_required", RefusalFor(refused, Second));
        Assert.Equal("Assigned", TextOf(await Technician.Client.ReadAsync($"work-orders/{work}"), "status"));
    }

    [Fact]
    public async Task ADeclarationOpensTheStart()
    {
        await RuleAsync(Reading(First, "Start"));
        var work = await GivenWorkAsync();

        var stranger = await SignInAsync("other", Role.Technician);
        Assert.NotEqual(HttpStatusCode.OK, (await ProveAsync(stranger.Client, work, First)).Status);
        Assert.Equal(Forbidden, (await ProveAsync(Admin, work, First)).Refusal);
        Assert.Equal(NotFound, (await ProveAsync(Technician.Client, work, Second)).Refusal);

        var proven = await ProveAsync(Technician.Client, work, First);
        Assert.Equal(HttpStatusCode.OK, proven.Status);
        Assert.True(proven.Body.EnumerateArray().Single().GetProperty("isMet").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        Assert.Equal(WrongStatus, (await ProveAsync(Technician.Client, work, First)).Refusal);
    }

    [Fact]
    public async Task ADeclarationOfAnotherPersonDoesNotCount()
    {
        await RuleAsync(Reading(First, "Start"));
        var second = await SignInAsync("second", Role.Technician);
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await ProveAsync(Technician.Client, work, First)).Status);

        await AssignAsync(work, second.Member);

        Assert.Equal(Unmet("document_required"), (await StartAsync(work, second.Client)).Refusal);
    }

    [Fact]
    public async Task AStepOfAnInspectionNeedsItsDeclaration()
    {
        await RuleAsync(Reading(First, "Step"));
        var inspection = await OfWorkAsync(await PublishedAsync());
        var work = (Guid)(await Organization.ExecuteAsync(
            "SELECT work_order_id FROM org.inspections WHERE id = $1", inspection))!;

        var refused = await AnswerAsync(Technician.Client, inspection, Seal, 0, YesNo(Seal, true));
        Assert.Equal(Unmet("document_required"), refused.Refusal);

        Assert.Equal(HttpStatusCode.OK, (await ProveAsync(Technician.Client, work, First)).Status);
        await AnswerAsync(inspection, YesNo(Seal, true), Seal);
    }

    [Fact]
    public async Task TheSolutionNoteHasItsLength()
    {
        await RuleAsync(new { id = First, stage = "HandIn", kind = "SolutionNote", leastCharacters = 20 });
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);

        Assert.Equal(Unmet("solution_too_short"), (await HandInAsync(work, "New seal.             ")).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work, "New seal at the pump.")).Status);
    }

    [Fact]
    public async Task WorkCannotBeClosedUntilTheUnitIsConfirmed()
    {
        await RuleAsync(new
        {
            id = First,
            stage = "HandIn",
            kind = "FinalMeasurement",
            quantity = "Pressure",
            unit = "Bar",
            least = 1,
            most = 6,
        });
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);

        Assert.Equal(Unmet("measurement_required"), (await HandInAsync(work)).Refusal);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"),
            (await ProveAsync(Technician.Client, work, First, new { value = 4.5 })).Refusal);
        Assert.Equal(
            Unmet("unit_not_confirmed"),
            (await ProveAsync(Technician.Client, work, First, new { value = 4.5, unit = "Kilopascal" })).Refusal);
        Assert.Equal(Unmet("measurement_required"), (await HandInAsync(work)).Refusal);

        Assert.Equal(
            HttpStatusCode.OK,
            (await ProveAsync(Technician.Client, work, First, new { value = 4.5, unit = "Bar" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Fact]
    public async Task WorkThatComesBackIsProvenAgain()
    {
        await RuleAsync(Reading(First, "HandIn"));
        var work = await GivenWorkAsync();
        await StartAsync(work);
        await ProveAsync(Technician.Client, work, First);
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));

        await ActAsync(Admin, work, "return", version => new { version, reason = "It still leaks." });

        Assert.Equal(Unmet("document_required"), (await HandInAsync(work)).Refusal);
    }
}
