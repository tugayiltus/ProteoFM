using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ApprovalStepTests(DatabaseFixture database) : RoutingTestBase(database)
{
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");

    private static readonly (HttpStatusCode, string) StepOpen = (HttpStatusCode.Conflict, "approval.step_open");

    private static readonly (HttpStatusCode, string) NotYours = (HttpStatusCode.Forbidden, "approval.not_yours");

    [Fact]
    public async Task NobodyWorksBeforeTheLastApproval()
    {
        var (first, second) = (await SignInAsync("first", Role.Planner), await SignInAsync("second", Role.Planner));
        var technician = await SignInAsync("tech", Role.Technician);
        var request = await SendForAsync(Approver(first.Member), Approver(second.Member));
        var number = await NumberAsync(request);

        var early = await ApproveAsync(Admin, request);
        var outOfTurn = await DecideStepAsync(second.Client, request, 2, "approve");
        var foreign = await DecideStepAsync(second.Client, request, 1, "approve");
        var one = await DecideStepAsync(first.Client, request, 1, "approve");
        var between = await ApproveAsync(Admin, request);
        var started = await technician.Client.PostAsync(
            $"work-orders/{request}/start", new { version = await VersionOfRequestAsync(request) });
        var two = await DecideStepAsync(second.Client, request, 2, "approve");
        var open = await StatusAsync(request);
        var last = await ApproveAsync(Admin, request);

        Assert.Equal(StepOpen, early.Refusal);
        Assert.Equal(NotFound, outOfTurn.Refusal);
        Assert.Equal(NotYours, foreign.Refusal);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (one.Status, two.Status));
        Assert.Equal(StepOpen, between.Refusal);
        Assert.NotEqual(HttpStatusCode.OK, started.Status);
        Assert.Equal("PendingApproval", open);
        Assert.Equal(HttpStatusCode.OK, last.Status);
        Assert.Equal("Open", await StatusAsync(request));
        Assert.Equal(number, await NumberAsync(request));
    }

    [Fact]
    public async Task TheStepsDoNotCountAsTheAnswerToTheRequester()
    {
        var approver = await SignInAsync("first", Role.Planner);
        var request = await SendForAsync(Approver(approver.Member));

        await DecideStepAsync(approver.Client, request, 1, "approve");
        var between = await DecidedAtAsync(request);
        await ApproveAsync(Admin, request);

        Assert.IsType<DBNull>(between);
        Assert.IsType<DateTime>(await DecidedAtAsync(request));
    }

    [Fact]
    public async Task ARefusedStepRefusesTheRequest()
    {
        var (approver, second) = (await SignInAsync("first", Role.Planner), await SignInAsync("second", Role.Planner));
        var request = await SendForAsync(Approver(approver.Member), Approver(second.Member));

        var silent = await DecideStepAsync(approver.Client, request, 1, "reject", reason: " ");
        var refused = await DecideStepAsync(approver.Client, request, 1, "reject", reason: "Not this year");
        var mine = await Requester.Client.ReadAsync($"requests/mine/{request}");

        Assert.Equal(["reason"], silent.Fields);
        Assert.Equal(HttpStatusCode.OK, refused.Status);
        Assert.Equal(("Rejected", "Not this year"), (TextOf(mine, "status"), TextOf(mine, "message")));
        Assert.Equal(WrongStatus, (await ApproveAsync(Admin, request)).Refusal);
        Assert.Equal(1L, await CountStepsAsync(request, "decision = 'Rejected' AND reason = 'Not this year'"));
        Assert.Equal(1L, await CountStepsAsync(request, "opened_at IS NULL"));
    }

    [Fact]
    public async Task TwoDecisionsAtTheSameMomentGiveOneResult()
    {
        var approver = await SignInAsync("first", Role.Planner);
        var request = await SendForAsync(Approver(approver.Member));
        await ApprovalStepAsync(request, 1);

        var answers = await Task.WhenAll(
            DecideStepAsync(approver.Client, request, 1, "approve", version: 1),
            DecideStepAsync(approver.Client, request, 1, "reject", version: 1));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
        Assert.Equal(1L, await CountStepsAsync(request, "decided_at IS NOT NULL"));
        Assert.Equal(2, await VersionOfRequestAsync(request));
    }

    [Fact]
    public async Task TheSameRequestSentTwiceHasItsStepsOnce()
    {
        var approver = await SignInAsync("first", Role.Planner);
        await PublishRulesAsync(Rule(new { categoryId = Category }, await CreateTeamAsync(), approvers: [Approver(approver.Member)]));
        var key = Guid.NewGuid().ToString();

        var first = await SendAsync(Requester.Client, key: key);
        var again = await SendAsync(Requester.Client, key: key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.request_approval_steps WHERE tenant_id = $1", Organization.Id));
        Assert.Equal(1L, await CountQuestionsAsync(await ApprovalStepAsync(first.Id, 1), approver.Member));
    }

    [Fact]
    public async Task AStepOfSomebodyWhoLeftCanBePassedOn()
    {
        var (gone, next) = (await SignInAsync("gone", Role.Planner), await SignInAsync("next", Role.Planner));
        var technician = await SignInAsync("tech", Role.Technician);
        var request = await SendForAsync(Approver(gone.Member));
        var early = await DecideStepAsync(next.Client, request, 1, "pass-on", next.Member);
        await Organization.DeactivateMemberAsync(gone.Email);

        var wrong = await DecideStepAsync(next.Client, request, 1, "pass-on", technician.Member);
        var passed = await DecideStepAsync(next.Client, request, 1, "pass-on", next.Member);
        var approved = await DecideStepAsync(next.Client, request, 1, "approve");

        Assert.Equal(NotYours, early.Refusal);
        Assert.Equal(WrongTarget, wrong.Refusal);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (passed.Status, approved.Status));
        var history = ItemsOf(await Admin.ReadAsync($"work-orders/{request}/history"));
        Assert.Contains(history, row => TextOf(row, "action") == "request.step_passed_on");
    }

    [Fact]
    public async Task AnApproverWithoutTheRightDecidesNothingAndCanBeReplaced()
    {
        var (approver, next) = (await SignInAsync("first", Role.Planner), await SignInAsync("next", Role.Planner));
        var request = await SendForAsync(Approver(approver.Member));
        await MoveRightAsync(approver.Member, await Admin.AddFacilityAsync("F-2"));

        var refused = await DecideStepAsync(approver.Client, request, 1, "approve");
        var passed = await DecideStepAsync(Admin, request, 1, "pass-on", next.Member);

        Assert.Equal(NotFound, refused.Refusal);
        Assert.Equal(HttpStatusCode.OK, passed.Status);
        Assert.Equal(1L, await CountQuestionsAsync(await ApprovalStepAsync(request, 1), next.Member));
    }

    [Fact]
    public async Task TheApproverPassesAStepOnAndOthersDoOnlyAfterItsTime()
    {
        var (approver, next) = (await SignInAsync("first", Role.Planner), await SignInAsync("next", Role.Planner));
        var request = await SendForAsync(Approver(approver.Member, minutes: 60));

        var handed = await DecideStepAsync(approver.Client, request, 1, "pass-on", next.Member);
        var early = await DecideStepAsync(Admin, request, 1, "pass-on", approver.Member);
        await Organization.ExecuteAsync(
            "UPDATE org.request_approval_steps SET due_at = opened_at - interval '1 minute' WHERE work_order_id = $1", request);
        var late = await DecideStepAsync(Admin, request, 1, "pass-on", approver.Member);

        Assert.Equal(HttpStatusCode.OK, handed.Status);
        Assert.Equal(NotYours, early.Refusal);
        Assert.Equal(HttpStatusCode.OK, late.Status);
        Assert.Equal(1L, await CountStepsAsync(request, "due_at = opened_at + interval '60 minutes'"));
    }

    [Fact]
    public async Task ARequestThatIsTakenBackEndsItsStep()
    {
        var approver = await SignInAsync("first", Role.Planner);
        var request = await SendForAsync(Approver(approver.Member));

        var cancelled = await Requester.Client.PostAsync($"requests/mine/{request}/cancel", new { version = 1 });

        Assert.Equal(HttpStatusCode.OK, cancelled.Status);
        Assert.Equal(1L, await CountStepsAsync(request, "decision = 'Ended'"));
        Assert.Equal(WrongStatus, (await DecideStepAsync(approver.Client, request, 1, "approve")).Refusal);
    }

    [Fact]
    public async Task OnlyPeopleWhoMayDecideAreOffered()
    {
        var approver = await SignInAsync("first", Role.Planner);
        var technician = await SignInAsync("tech", Role.Technician);
        var request = await SendForAsync(Approver(approver.Member));

        var offered = ItemsOf(await approver.Client.ReadAsync($"work-orders/{request}/approvers"))
            .Select(row => row.GetProperty("id").GetGuid()).ToList();

        Assert.Contains(approver.Member, offered);
        Assert.DoesNotContain(technician.Member, offered);
        Assert.Equal(
            HttpStatusCode.Forbidden, (await technician.Client.GetAsync($"work-orders/{request}/approvers")).Status);
    }

    [Fact]
    public async Task TheListShowsWhatWaitsForWhom()
    {
        var (first, second) = (await SignInAsync("first", Role.Planner), await SignInAsync("second", Role.Planner));
        var department = await AddDepartmentAsync("SALES", Requester.Member);
        var request = await SendForAsync(Approver(first.Member, minutes: 60), Approver(second.Member));

        var row = Assert.Single(await ListAsync(first.Client, "waitingForMe=true"));
        var notYet = await ListAsync(second.Client, "waitingForMe=true");
        var all = await ListAsync(second.Client, $"departmentId={department}");
        var elsewhere = await ListAsync(second.Client, $"departmentId={await AddDepartmentAsync("LEGAL")}");
        await DecideStepAsync(first.Client, request, 1, "approve", reason: "In the budget");
        var later = Assert.Single(await ListAsync(second.Client, "waitingForMe=true"));

        Assert.Empty(notYet);
        Assert.Single(all);
        Assert.Empty(elsewhere);
        Assert.Equal("Rule", TextOf(row.GetProperty("route"), "ruleName"));
        Assert.Equal(1, row.GetProperty("route").GetProperty("number").GetInt32());
        var steps = later.GetProperty("steps");
        Assert.Equal(2, steps.GetArrayLength());
        Assert.Equal(("Approved", "In the budget"), (TextOf(steps[0], "decision"), TextOf(steps[0], "reason")));
        Assert.Equal(second.Member, steps[1].GetProperty("approverId").GetGuid());
        Assert.True(steps[1].GetProperty("mayDecide").GetBoolean());
        Assert.Empty(await ListAsync(first.Client, "waitingForMe=true"));
    }

    [Fact]
    public async Task TheDetailsKeepTheStepsForThePlanners()
    {
        var (first, second) = (await SignInAsync("first", Role.Planner), await SignInAsync("second", Role.Planner));
        var next = await SignInAsync("next", Role.Planner);
        var technician = await SignInAsync("tech", Role.Technician);
        var team = await CreateTeamAsync(technician.Member);
        var request = await SendForAsync(Approver(first.Member, minutes: 60), Approver(second.Member));
        await DecideStepAsync(first.Client, request, 1, "pass-on", next.Member, reason: "On holiday");
        await DecideStepAsync(next.Client, request, 1, "approve", reason: "In the budget");
        await DecideStepAsync(second.Client, request, 2, "approve");
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(Admin, request, team)).Status);

        var steps = (await Admin.ReadAsync($"work-orders/{request}")).GetProperty("steps");
        var worker = await technician.Client.ReadAsync($"work-orders/{request}");

        Assert.Equal(2, steps.GetArrayLength());
        Assert.False(steps[0].GetProperty("isMine").GetBoolean());
        Assert.True((await next.Client.ReadAsync($"work-orders/{request}")).GetProperty("steps")[0].GetProperty("isMine").GetBoolean());
        Assert.Equal(next.Member, steps[0].GetProperty("approverId").GetGuid());
        Assert.Equal(("Approved", "In the budget"), (TextOf(steps[0], "decision"), TextOf(steps[0], "reason")));
        Assert.Equal(JsonValueKind.String, steps[0].GetProperty("openedAt").ValueKind);
        Assert.Equal(JsonValueKind.String, steps[0].GetProperty("decidedAt").ValueKind);
        var transfer = Assert.Single(steps[0].GetProperty("transfers").EnumerateArray());
        Assert.Equal("On holiday", TextOf(transfer, "reason"));
        Assert.Equal(TextOf(transfer, "fromName"), TextOf(transfer, "actorName"));
        Assert.Equal(TextOf(steps[0], "approverName"), TextOf(transfer, "toName"));
        Assert.Equal(0, steps[1].GetProperty("transfers").GetArrayLength());
        Assert.Equal(0, worker.GetProperty("steps").GetArrayLength());
    }

    [Fact]
    public async Task ASensitiveRequestKeepsItsStepsInTheTeam()
    {
        var (member, stranger) = (await SignInAsync("member", Role.Planner), await SignInAsync("stranger", Role.Planner));
        var request = await SendForAsync(Approver(member.Member));
        await MakeSensitiveAsync(Category, await CreateTeamAsync(member.Member));
        await DecideStepAsync(member.Client, request, 1, "reject", reason: "Not this year");

        var inside = await member.Client.ReadAsync($"work-orders/{request}");
        var outside = await stranger.Client.GetAsync($"work-orders/{request}");

        Assert.Equal("Rejected", TextOf(Assert.Single(inside.GetProperty("steps").EnumerateArray()), "decision"));
        Assert.Equal(NotFound, outside.Refusal);
    }

    [Fact]
    public async Task TheListTellsForEachFacilityWhoMayDecide()
    {
        var approver = await SignInAsync("first", Role.Planner);
        var place = await Admin.AddFacilityAsync("F-2");
        await PublishRulesAsync(
            Rule(new { categoryId = Category }, await CreateTeamAsync(), approvers: [Approver(approver.Member)]));
        await SendAsync(Admin);
        await SendAsync(Admin);
        await SendAsync(Admin, facility: place);
        await MoveRightAsync(approver.Member, place);

        var rows = await ListAsync(Admin, string.Empty);

        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Equal(
            row.GetProperty("facilityId").GetGuid() == place,
            row.GetProperty("steps")[0].GetProperty("mayDecide").GetBoolean()));
    }

    [Fact]
    public async Task TheListShowsTheAnswersOfTheForm()
    {
        var form = Terminal();
        var service = await AddServiceAsync("Terminal fault", form.Definition);
        var asked = await AskAsync(Requester.Client, await VersionOfAsync(service), form.Answers());

        var row = Assert.Single(await ListAsync(Admin, string.Empty));

        Assert.Equal(HttpStatusCode.Created, asked.Status);
        Assert.Equal("Terminal fault", TextOf(row.GetProperty("form"), "title"));
        Assert.NotEqual(0, row.GetProperty("form").GetProperty("fields").GetArrayLength());
    }

    [Fact]
    public async Task AForeignSensitiveRequestLeavesNoTrace()
    {
        var (member, stranger) = (await SignInAsync("member", Role.Planner), await SignInAsync("stranger", Role.Planner));
        var colleague = await SignInAsync("colleague", Role.Planner);
        var request = await SendForAsync(Approver(member.Member), Approver(stranger.Member));
        await MakeSensitiveAsync(Category, await CreateTeamAsync(member.Member, colleague.Member));

        var list = await stranger.Client.ReadAsync("approvals");
        Answer[] refused =
        [
            await DecideStepAsync(stranger.Client, request, 1, "approve"),
            await DecideStepAsync(stranger.Client, request, 1, "reject"),
            await DecideStepAsync(stranger.Client, request, 1, "pass-on", stranger.Member),
            await stranger.Client.GetAsync($"work-orders/{request}/approvers"),
            await stranger.Client.GetAsync($"work-orders/{request}/history"),
        ];
        var given = await DecideStepAsync(member.Client, request, 1, "pass-on", stranger.Member);
        var approved = await DecideStepAsync(member.Client, request, 1, "approve");
        var row = Assert.Single(await ListAsync(member.Client, string.Empty));
        var passed = await DecideStepAsync(member.Client, request, 2, "pass-on", colleague.Member);

        Assert.Empty(ItemsOf(list));
        Assert.Equal(0, list.GetProperty("total").GetInt32());
        Assert.All(refused, answer => Assert.Equal(NotFound, answer.Refusal));
        Assert.Equal(WrongTarget, given.Refusal);
        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.False(row.GetProperty("steps")[1].GetProperty("mayDecide").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, passed.Status);
        Assert.Equal(0L, await CountQuestionsAsync(await ApprovalStepAsync(request, 2), stranger.Member));
    }

    [Fact]
    public async Task AStepWhoseApproverLostTheRightBeforeItOpensAsksThoseWhoCanPassItOn()
    {
        var (first, lost) = (await SignInAsync("first", Role.Planner), await SignInAsync("lost", Role.Planner));
        var next = await SignInAsync("next", Role.Planner);
        var technician = await SignInAsync("tech", Role.Technician);
        var request = await SendForAsync(Approver(first.Member), Approver(lost.Member));
        await MoveRightAsync(lost.Member, await Admin.AddFacilityAsync("F-2"));

        await DecideStepAsync(first.Client, request, 1, "approve");
        var step = await ApprovalStepAsync(request, 2);

        Assert.Equal(1L, await CountQuestionsAsync(step, next.Member));
        Assert.Equal(1L, await CountQuestionsAsync(step, first.Member));
        Assert.Equal(0L, await CountQuestionsAsync(step, lost.Member));
        Assert.Equal(0L, await CountQuestionsAsync(step, technician.Member));
        Assert.Single(await ListAsync(next.Client, "waitingForMe=true"));
    }

    /// <summary>The request is hidden from an approver with a limit, so the others are asked and can pass the step on.</summary>
    [Fact]
    public async Task AStepOfAnApproverWhoMayNotSeeRequestsAsksTheOthers()
    {
        var (first, limited) = (await SignInAsync("first", Role.Planner), await SignInAsync("limited", Role.Planner));
        var next = await SignInAsync("next", Role.Planner);
        var request = await SendForAsync(Approver(first.Member), Approver(limited.Member));
        await LimitToAsync(limited.Member, "calibration");

        await DecideStepAsync(first.Client, request, 1, "approve");
        var step = await ApprovalStepAsync(request, 2);
        var row = Assert.Single(await ListAsync(next.Client, "waitingForMe=true"));

        Assert.Equal(1L, await CountQuestionsAsync(step, next.Member));
        Assert.Equal(0L, await CountQuestionsAsync(step, limited.Member));
        Assert.False(row.GetProperty("steps")[1].GetProperty("mayDecide").GetBoolean());
        Assert.Empty(await ListAsync(limited.Client, "waitingForMe=true"));
        Assert.Equal(NotFound, (await DecideStepAsync(limited.Client, request, 2, "approve")).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await DecideStepAsync(next.Client, request, 2, "pass-on", next.Member)).Status);
    }

    [Fact]
    public async Task APersonWhoMayNotSeeRequestsIsNotOfferedAsApprover()
    {
        var (first, limited) = (await SignInAsync("first", Role.Planner), await SignInAsync("limited", Role.Planner));
        var request = await SendForAsync(Approver(first.Member));
        await LimitToAsync(limited.Member, "calibration");

        var offered = ItemsOf(await first.Client.ReadAsync($"work-orders/{request}/approvers"))
            .Select(row => row.GetProperty("id").GetGuid()).ToList();

        Assert.Contains(first.Member, offered);
        Assert.DoesNotContain(limited.Member, offered);
        Assert.Equal(WrongTarget, (await DecideStepAsync(first.Client, request, 1, "pass-on", limited.Member)).Refusal);
    }

    [Fact]
    public async Task AStepWhoseApproverLosesTheRightLaterWaitsForThoseWhoCanPassItOn()
    {
        var (lost, next) = (await SignInAsync("lost", Role.Planner), await SignInAsync("next", Role.Planner));
        var elsewhere = await SignInAsync("elsewhere", Role.Planner);
        var place = await Admin.AddFacilityAsync("F-2");
        await MoveRightAsync(elsewhere.Member, place);
        await SendForAsync(Approver(lost.Member));

        var before = await ListAsync(next.Client, "waitingForMe=true");
        await MoveRightAsync(lost.Member, place);
        var after = await ListAsync(next.Client, "waitingForMe=true");

        Assert.Empty(before);
        Assert.False(Assert.Single(after).GetProperty("steps")[0].GetProperty("mayDecide").GetBoolean());
        Assert.Empty(await ListAsync(lost.Client, "waitingForMe=true"));
        Assert.Empty(await ListAsync(elsewhere.Client, "waitingForMe=true"));
    }

    [Fact]
    public async Task AStepOfSomebodyOutsideTheHandlingTeamWaitsForTheTeam()
    {
        var (member, outside) = (await SignInAsync("member", Role.Planner), await SignInAsync("outside", Role.Planner));
        var request = await SendForAsync(Approver(outside.Member));

        await MakeSensitiveAsync(Category, await CreateTeamAsync(member.Member));

        Assert.Equal(request, Assert.Single(await ListAsync(member.Client, "waitingForMe=true")).GetProperty("id").GetGuid());
        Assert.Empty(await ListAsync(outside.Client, "waitingForMe=true"));
    }

    [Fact]
    public async Task NobodyGetsTwoStepsOfOneRequest()
    {
        var (first, second) = (await SignInAsync("first", Role.Planner), await SignInAsync("second", Role.Planner));
        var next = await SignInAsync("next", Role.Planner);
        var request = await SendForAsync(Approver(first.Member), Approver(second.Member));

        var early = await DecideStepAsync(first.Client, request, 1, "pass-on", second.Member);
        await DecideStepAsync(first.Client, request, 1, "approve");
        var back = await DecideStepAsync(second.Client, request, 2, "pass-on", first.Member);
        var offered = ItemsOf(await second.Client.ReadAsync($"work-orders/{request}/approvers"))
            .Select(row => row.GetProperty("id").GetGuid()).ToList();
        var passed = await DecideStepAsync(second.Client, request, 2, "pass-on", next.Member);

        Assert.All([early, back], answer =>
        {
            Assert.Equal(WrongTarget, answer.Refusal);
            Assert.Equal(["approverId"], answer.Fields);
        });
        Assert.DoesNotContain(first.Member, offered);
        Assert.Contains(next.Member, offered);
        Assert.Equal(HttpStatusCode.OK, passed.Status);
    }

    [Fact]
    public async Task AnApproverWhoAskedIsAskedToo()
    {
        var approver = await SignInAsync("first", Role.Planner);
        await PublishRulesAsync(
            Rule(new { categoryId = Category }, await CreateTeamAsync(), approvers: [Approver(approver.Member)]));

        var sent = await SendAsync(approver.Client);

        Assert.Equal(HttpStatusCode.Created, sent.Status);
        Assert.Equal(1L, await CountQuestionsAsync(await ApprovalStepAsync(sent.Id, 1), approver.Member));
    }

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(OrganizationClient person, string query) =>
        ItemsOf(await person.ReadAsync($"approvals?{query}"));

    private async Task<string> StatusAsync(Guid request) => (string)(await Organization.ExecuteAsync(
        "SELECT status FROM org.work_orders WHERE id = $1", request))!;

    private async Task<object?> NumberAsync(Guid request) => await Organization.ExecuteAsync(
        "SELECT sequence FROM org.work_orders WHERE id = $1", request);

    private async Task<object?> DecidedAtAsync(Guid request) => await Organization.ExecuteAsync(
        "SELECT decided_at FROM org.work_orders WHERE id = $1", request);

    private async Task<long> CountStepsAsync(Guid request, string condition) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM org.request_approval_steps WHERE work_order_id = $1 AND {condition}", request))!;
}
