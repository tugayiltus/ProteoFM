using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Only a planner who does not do the work lets one condition of it go, and only with a reason.</summary>
public sealed class FieldRuleExceptionTests(DatabaseFixture database) : FieldRuleTestBase(database)
{
    private const string Reason = "The tablet is broken.";

    [Fact]
    public async Task AnExceptionReleasesOneConditionOfOneWorkOrder()
    {
        await RuleAsync(
            Reading(First, "Start"),
            new { id = Second, stage = "Start", kind = "VideoWatched", subject = "Lockout film" });
        var (work, other) = (await GivenWorkAsync(), await GivenWorkAsync());

        Assert.Equal(HttpStatusCode.OK, (await ReleaseAsync(Admin, work, First)).Status);

        var refused = await StartAsync(work);
        Assert.Equal(Unmet("video_required"), refused.Refusal);
        Assert.False(refused.Body.GetProperty("errors").TryGetProperty(First.ToString(), out _));
        Assert.Equal(Unmet("document_required"), (await StartAsync(other)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ReleaseAsync(Admin, work, Second)).Status);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);

        var item = (await Technician.Client.ReadAsync(ConditionsOf(work))).EnumerateArray()
            .Single(one => one.GetProperty("id").GetGuid() == First);
        Assert.True(item.GetProperty("isReleased").GetBoolean());
        Assert.Equal(Reason, TextOf(item, "releaseReason"));
        Assert.Equal(2L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 "
            + "AND action = 'work_order.condition_released'", work));
    }

    [Fact]
    public async Task AnExceptionNeedsAReasonARightAndACondition()
    {
        await RuleAsync(Reading(First, "Start"));
        var work = await GivenWorkAsync();

        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"), (await ReleaseAsync(Admin, work, First, " ")).Refusal);
        Assert.Equal(Forbidden, (await ReleaseAsync(Technician.Client, work, First)).Refusal);
        Assert.Equal(NotFound, (await ReleaseAsync(Admin, work, Second)).Refusal);
        Assert.Equal(Unmet("document_required"), (await StartAsync(work)).Refusal);

        Assert.Equal(HttpStatusCode.OK, (await ReleaseAsync(Admin, work, First)).Status);
        Assert.Equal(Outdated, (await ReleaseAsync(Admin, work, First)).Refusal);
    }

    [Fact]
    public async Task NobodyReleasesTheOwnWorkAlsoNotBeforeTheyGetIt()
    {
        await RuleAsync(Reading(First, "Start"));
        var planner = await SignInAsync("planner", Role.Planner);
        await Organization.GrantAsync(planner.Member, Organization.FacilityId, Role.Technician);
        var own = await SaveWorkAsync(("assignment", new { assigneeId = planner.Member }));
        var later = await GivenWorkAsync();

        Assert.Equal(
            (HttpStatusCode.Conflict, "field_rule.own_exception"),
            (await ReleaseAsync(planner.Client, own, First)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ReleaseAsync(planner.Client, later, First)).Status);
        await AssignAsync(later, planner.Member);

        Assert.Equal(Unmet("document_required"), (await StartAsync(later, planner.Client)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ReleaseAsync(Admin, later, First)).Status);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(later, planner.Client)).Status);
    }

    [Fact]
    public async Task NobodyTakesTheRulesOffTheOwnWorkByChangingItsType()
    {
        await RuleAsync(Reading(First, "Start"));
        var planner = await SignInAsync("planner", Role.Planner);
        await Organization.GrantAsync(planner.Member, Organization.FacilityId, Role.Technician);
        var own = await SaveWorkAsync(("assignment", new { assigneeId = planner.Member }));
        var other = await OtherTypeAsync();

        Assert.Equal(
            (HttpStatusCode.Conflict, "field_rule.own_exception"),
            (await ChangeWorkAsync(planner.Client, own, other)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(planner.Client, own, WorkType)).Status);
        Assert.Equal(Unmet("document_required"), (await StartAsync(own, planner.Client)).Refusal);
        Assert.Equal(0L, await CountRuleChangesAsync(own, "true"));

        // Whoever gives the work back first can change it. The history shows that.
        await AssignAsync(own, null);
        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(planner.Client, own, other)).Status);
        Assert.Equal(1L, await CountRuleChangesAsync(
            own,
            "details->>'to' IS NULL AND (details->>'from')::uuid IN (SELECT id FROM org.field_rule_versions)"));
    }

    [Fact]
    public async Task AnotherTypeBringsItsRulesAndTheHistoryNamesThem()
    {
        var work = await GivenWorkAsync();
        var other = await OtherTypeAsync();
        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, other)).Status);
        Assert.Equal(0L, await CountRuleChangesAsync(work, "true"));
        await RuleAsync(Reading(First, "Start"));

        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, WorkType)).Status);

        Assert.Equal(1L, await CountRuleChangesAsync(
            work,
            "details->>'from' IS NULL AND (details->>'to')::uuid IN (SELECT id FROM org.field_rule_versions)"));
    }

    [Fact]
    public async Task OnlyPlannersReadTheReasonOfWorkThatNobodyHas()
    {
        await RuleAsync(Reading(First, "Start"));
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await ReleaseAsync(Admin, work, First)).Status);
        var colleague = await SignInAsync("colleague", Role.Technician);
        await AssignAsync(work, assignee: null, await CreateTeamAsync(colleague.Member));

        var seen = Assert.Single((await colleague.Client.ReadAsync(ConditionsOf(work))).EnumerateArray());

        Assert.True(seen.GetProperty("isReleased").GetBoolean());
        Assert.Null(TextOf(seen, "releaseReason"));
        Assert.Equal(
            Reason, TextOf((await Admin.ReadAsync(ConditionsOf(work))).EnumerateArray().Single(), "releaseReason"));
    }

    private async Task<long> CountRuleChangesAsync(Guid work, string condition) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 "
        + $"AND action = 'work_order.field_rules_changed' AND {condition}", work))!;

    private async Task<Answer> ReleaseAsync(
        OrganizationClient person, Guid work, Guid condition, string reason = Reason) => await person.PostAsync(
        $"{ConditionsOf(work)}/{condition}/release", new { version = await WorkVersionAsync(work), reason });
}
