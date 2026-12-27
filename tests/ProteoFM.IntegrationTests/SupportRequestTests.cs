using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// A technician asks for support or for a handover, and a planner decides (ADR-0064). Runs alone, because the
/// notifications go out for every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class SupportRequestTests(DatabaseFixture database) : PlanningTestBase(database)
{
    private const int Worked = 5;
    private const string Attempted = "The seal was changed twice.";
    private const string Need = "Somebody who knows this pump.";

    /// <summary>What the end of the membership and the clearing leave behind.</summary>
    private const string Clear =
        "UPDATE identity.memberships SET is_active = false, personal_data_cleared_at = now(), version = version + 1 "
        + "WHERE id = $1";

    private static readonly (HttpStatusCode, string) Decided = Refused("support_request.decided");

    /// <summary>The words are there for the planner, and nothing else changes.</summary>
    [Theory]
    [InlineData("Support")]
    [InlineData("Handover")]
    public async Task TheRequestAloneChangesNothing(string kind)
    {
        var work = await BeginAsync();
        var before = await ReadWorkAsync(work);

        var asked = await AskAsync(work, kind);

        Assert.True(asked.Status == HttpStatusCode.Created, $"{asked.Status} {asked.Body}");
        var after = await ReadWorkAsync(work);
        Assert.Equal(before.GetProperty("version").GetInt32(), after.GetProperty("version").GetInt32());
        Assert.Equal("InProgress", TextOf(after, "status"));
        Assert.Equal(Member, AssigneeOf(after));
        Assert.Equal(1, await CountAsync("org.time_entries", "ended_at IS NULL"));
        var shown = await ReadOnlyAsync(work);
        Assert.Equal(Attempted, TextOf(shown, "attempted"));
        Assert.Equal(Need, TextOf(shown, "need"));
        Assert.Equal("Waiting", TextOf(shown, "state"));
        Assert.Equal(EmailOf("tech"), TextOf(shown, "personName"));
        var history = ItemsOf(await Planner.ReadAsync($"work-orders/{work}/history"));
        Assert.Contains(history, row => TextOf(row, "action") == "work_order.support_requested");
        Assert.Contains(history, row => TextOf(row, "action") == "work_order.started");
        Assert.Equal(work, Assert.Single(await ListAsync()).GetProperty("workOrderId").GetGuid());
    }

    /// <summary>A pause has a reason and waits for nobody.</summary>
    [Fact]
    public async Task APauseIsNoRequest()
    {
        var work = await BeginAsync();

        await ActAsync(Technician, work, "hold", version => new { version, reason = "Parts", note = "Seal is missing." });

        Assert.Empty(await ListAsync());
        Assert.Equal(0, await CountAsync("org.work_support_requests"));
        Assert.Equal(HttpStatusCode.Created, (await AskAsync(work, "Handover")).Status);
        Assert.Equal("Parts", TextOf(await ReadWorkAsync(work), "holdReason"));
    }

    [Fact]
    public async Task ARefusedHandoverLeavesTheWorkWhereItIs()
    {
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Handover");
        var version = await WorkVersionAsync(work);

        var refused = await RefuseAsync(work, asked.Id);

        Assert.Equal(HttpStatusCode.OK, refused.Status);
        Assert.Equal("Refused", TextOf(refused.Body, "state"));
        var after = await ReadWorkAsync(work);
        Assert.Equal(version, after.GetProperty("version").GetInt32());
        Assert.Equal(Member, AssigneeOf(after));
        Assert.Equal(1, await CountAsync("org.time_entries", "ended_at IS NULL"));
        Assert.Equal(Decided, (await ApproveAsync(work, asked.Id, (await SignInAsync("next", Role.Technician)).Member)).Refusal);
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New seal." });
        Assert.Empty(await ListAsync());
    }

    [Fact]
    public async Task AnApprovedHandoverEndsTheTimeOnceAndClosesTheWorkForTheFormerPerson()
    {
        var next = await SignInAsync("next", Role.Technician);
        var work = await BeginAsync();
        await CommentAsync(Technician, work, "The valve is closed.");
        Api.Clock.Advance(TimeSpan.FromMinutes(Worked));
        var asked = await AskAsync(work, "Handover");

        var approved = await ApproveAsync(work, asked.Id, next.Member);

        Assert.True(approved.Status == HttpStatusCode.OK, $"{approved.Status} {approved.Body}");
        Assert.Equal("Approved", TextOf(approved.Body, "state"));
        Assert.Equal(next.Email, TextOf(approved.Body, "toName"));
        Api.Clock.Advance(TimeSpan.FromMinutes(Worked));
        var after = await ReadWorkAsync(work);
        Assert.Equal(next.Member, AssigneeOf(after));
        Assert.Equal("Assigned", TextOf(after, "status"));
        var time = Assert.Single(ItemsOf(await next.Client.ReadAsync($"work-orders/{work}/time-entries")));
        Assert.Equal(Worked, time.GetProperty("minutes").GetInt32());
        Assert.Equal(EmailOf("tech"), TextOf(time, "personName"));
        Assert.Equal(1, await CountAsync("org.work_order_comments", "text = 'The valve is closed.'"));

        Assert.Equal(NotFound, (await Technician.GetAsync($"work-orders/{work}")).Refusal);
        Assert.Equal(NotFound, (await Technician.PostAsync(
            $"work-orders/{work}/start", new { version = await WorkVersionAsync(work) })).Refusal);
        await ActAsync(next.Client, work, "start");
    }

    /// <summary>Nobody gets work by a handover that would stand in the list of affected work at once.</summary>
    [Theory]
    [InlineData("schedule.no_zone")]
    [InlineData("schedule.no_work_type")]
    [InlineData("schedule.no_skill")]
    [InlineData("schedule.absent")]
    public async Task AHandoverKeepsTheConditionsOfTheWork(string reason)
    {
        var next = await SignInAsync("next", Role.Technician);
        var able = await SignInAsync("able", Role.Technician);
        var work = await AddPlacedWorkAsync(dueAt: At(Tomorrow, Noon), assignee: Member);
        await ActAsync(Technician, work, "start");
        var asked = await AskAsync(work, "Handover");
        switch (reason)
        {
            case "schedule.no_zone":
                await AddZoneAsync("Site", null, Member, able.Member);
                break;
            case "schedule.no_work_type":
                await SetProfileAsync(next.Member, [], await TypeOfAsync("calibration"));
                break;
            case "schedule.no_skill":
                await QualifyAsync(able.Member, await AddQualifiedSkillAsync());
                break;
            default:
                await ApproveAsync(await AskForLeaveAsync(next.Client, Tomorrow, Tomorrow));
                break;
        }

        var refused = await ApproveAsync(work, asked.Id, next.Member);

        Assert.Equal(Refused(reason), refused.Refusal);
        await StaysWithThePersonAsync(work);
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(work, asked.Id, able.Member)).Status);
        Assert.Equal(able.Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Empty(await ReadAffectedAsync());
    }

    [Fact]
    public async Task AHandoverGoesToNobodyWhoseLimitHidesTheWork()
    {
        var next = await SignInAsync("next", Role.Technician);
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Handover");
        await LimitToAsync(next.Member, "calibration");

        var refused = await ApproveAsync(work, asked.Id, next.Member);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), refused.Refusal);
        await StaysWithThePersonAsync(work);
    }

    /// <summary>One planner names one person, another one somebody else, at the same moment.</summary>
    [Fact]
    public async Task TwoApprovalsAtTheSameMomentGiveOneResult()
    {
        var first = await SignInAsync("first", Role.Technician);
        var second = await SignInAsync("second", Role.Technician);
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Handover");
        var version = await WorkVersionAsync(work);

        var answers = await Task.WhenAll(
            ApproveAsync(work, asked.Id, first.Member, version), ApproveAsync(work, asked.Id, second.Member, version));

        var isFirst = answers[0].Status == HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, answers[isFirst ? 0 : 1].Status);
        Assert.Equal(Refused("version.conflict"), answers[isFirst ? 1 : 0].Refusal);
        Assert.Equal(isFirst ? first.Member : second.Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(version + 1, await WorkVersionAsync(work));
        Assert.Equal(1, await CountAsync("org.time_entries"));
        Assert.Equal(1, await CountAsync("org.time_entries", "ended_at IS NOT NULL"));
        Assert.Equal(1, await CountAsync("platform.audit_events", "action = 'work_order.assigned'"));
        Assert.Equal(Decided, (await ApproveAsync(work, asked.Id, first.Member)).Refusal);
    }

    [Fact]
    public async Task ApprovedSupportLeavesTheWorkWithThePerson()
    {
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Support");
        var version = await WorkVersionAsync(work);

        var named = await ApproveAsync(work, asked.Id, Member);
        var approved = await ApproveAsync(work, asked.Id, null, note: "Help comes at two.");

        Assert.Equal(HttpStatusCode.BadRequest, named.Status);
        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal("Help comes at two.", TextOf(await ReadOnlyAsync(work), "decisionNote"));
        Assert.Equal(version, await WorkVersionAsync(work));
        Assert.Equal(1, await CountAsync("org.time_entries", "ended_at IS NULL"));
    }

    [Fact]
    public async Task OnlyThePersonWhoDoesTheWorkAsksAndOnlyOnce()
    {
        var other = await SignInAsync("other", Role.Technician);
        var work = await BeginAsync();

        Assert.Equal(NotFound, (await AskAsync(work, "Support", other.Client)).Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await AskAsync(work, "Support", Planner)).Refusal);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await Technician.PostAsync(Of(work), new { kind = "Support", attempted = " ", need = Need })).Status);
        var asked = await AskAsync(work, "Support");
        Assert.Equal(Refused("support_request.waiting"), (await AskAsync(work, "Handover")).Refusal);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await Technician.PostAsync($"{Of(work)}/{asked.Id}/refuse", new { note = "No." })).Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await Technician.GetAsync("support-requests")).Refusal);
    }

    /// <summary>A planner gave the work to somebody else on another way. The old request must not take it away again.</summary>
    [Fact]
    public async Task AnotherAssignmentEndsTheRequest()
    {
        var next = await SignInAsync("next", Role.Technician);
        var third = await SignInAsync("third", Role.Technician);
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Handover");

        await AssignAsync(work, next.Member);

        Assert.Empty(await ListAsync());
        Assert.Equal("Lapsed", TextOf(await ReadOnlyAsync(work), "state"));
        Assert.Equal(Decided, (await ApproveAsync(work, asked.Id, third.Member)).Refusal);
        Assert.Equal(next.Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(HttpStatusCode.Created, (await AskAsync(work, "Support", next.Client)).Status);
        Assert.Single(await ListAsync());
    }

    /// <summary>The same limits as everywhere: whoever does not see the work does not see the request.</summary>
    [Fact]
    public async Task ALimitByWorkTypeHidesTheRequest()
    {
        var limited = await SignInAsync("limited", Role.Planner);
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Handover");
        await LimitToAsync(limited.Member, "calibration");

        Assert.Empty(ItemsOf(await limited.Client.ReadAsync("support-requests")));
        Assert.Equal(NotFound, (await limited.Client.GetAsync(Of(work))).Refusal);
        Assert.Equal(
            NotFound, (await limited.Client.PostAsync($"{Of(work)}/{asked.Id}/refuse", new { note = "No." })).Refusal);
    }

    [Fact]
    public async Task ThePlannerAndThenThePersonAreTold()
    {
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Support");
        await DeliverAsync();
        Assert.Contains("SupportRequested", await KindsAsync(Planner));
        Assert.DoesNotContain("SupportRequested", await KindsAsync(Technician));

        await RefuseAsync(work, asked.Id);
        await DeliverAsync();

        Assert.Contains("SupportDecided", await KindsAsync(Technician));
    }

    /// <summary>The database keeps the rule too, for two requests that come at the same moment.</summary>
    [Fact]
    public async Task TheDatabaseRefusesASecondRequestThatWaits()
    {
        var work = await BeginAsync();
        await AskAsync(work, "Support");

        var refused = await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(
            "INSERT INTO org.work_support_requests (tenant_id, id, work_order_id, kind, membership_id, attempted, need, "
            + "state, created_at) SELECT tenant_id, gen_random_uuid(), work_order_id, kind, membership_id, attempted, "
            + "need, state, created_at FROM org.work_support_requests WHERE work_order_id = $1", work));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
    }

    /// <summary>The person is cleared while the question waits for the organization. Afterwards nothing is written.</summary>
    [Fact]
    public async Task AQuestionThatWaitsForTheClearingLeavesNoWords()
    {
        var work = await BeginAsync();
        await using var held = await HeldOrganization.HoldAsync(Database, Organization);

        var asked = AskAsync(work, "Support");
        await held.ChangeWhenBlockedAsync(Clear, Member);

        Assert.NotEqual(HttpStatusCode.Created, (await asked).Status);
        Assert.Equal(0, await CountAsync("org.work_support_requests"));
    }

    /// <summary>The same for the planner, who can still decide, but not with words about the person.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADecisionThatWaitsForTheClearingLeavesNoWords(bool isApproved)
    {
        var next = await SignInAsync("next", Role.Technician);
        var work = await BeginAsync();
        var asked = await AskAsync(work, "Handover");
        var version = await WorkVersionAsync(work);
        await using var held = await HeldOrganization.HoldAsync(Database, Organization);

        var decided = isApproved
            ? ApproveAsync(work, asked.Id, next.Member, version, "Went home ill.")
            : RefuseAsync(work, asked.Id);
        await held.ChangeWhenBlockedAsync(Clear, Member);

        Assert.Equal(HttpStatusCode.OK, (await decided).Status);
        Assert.Equal(1, await CountAsync("org.work_support_requests", "decision_note LIKE '#%'"));
    }

    private static string Of(Guid work) => $"work-orders/{work}/support-requests";

    private async Task<Guid> BeginAsync()
    {
        var work = await CreateWorkAsync(Member);
        await ActAsync(Technician, work, "start");
        return work;
    }

    private Task<Answer> AskAsync(Guid work, string kind, OrganizationClient? person = null) =>
        (person ?? Technician).PostAsync(Of(work), new { kind, attempted = Attempted, need = Need });

    private async Task<Answer> ApproveAsync(Guid work, Guid id, Guid? next, int? version = null, string? note = null) =>
        await Planner.PostAsync(
            $"{Of(work)}/{id}/approve",
            new { version = version ?? await WorkVersionAsync(work), assigneeId = next, note });

    /// <summary>A refused approval leaves the request, the person and the running time as they were.</summary>
    private async Task StaysWithThePersonAsync(Guid work)
    {
        Assert.Equal("Waiting", TextOf(await ReadOnlyAsync(work), "state"));
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(work)));
        Assert.Equal(1, await CountAsync("org.time_entries", "ended_at IS NULL"));
    }

    private Task<Answer> RefuseAsync(Guid work, Guid id) =>
        Planner.PostAsync($"{Of(work)}/{id}/refuse", new { note = "Nobody else is free." });

    private async Task<IReadOnlyList<JsonElement>> ListAsync() =>
        ItemsOf(await Planner.ReadAsync($"support-requests?facilityId={Organization.FacilityId}"));

    private async Task<JsonElement> ReadOnlyAsync(Guid work) =>
        Assert.Single((await Planner.ReadAsync(Of(work))).EnumerateArray());

    private static async Task<IReadOnlyList<string?>> KindsAsync(OrganizationClient person) =>
        [.. ItemsOf(await person.ReadAsync("notifications")).Select(row => TextOf(row, "kind"))];
}
