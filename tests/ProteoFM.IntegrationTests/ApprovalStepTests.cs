using System.Net;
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

        Assert.Equal(first.Id, again.Id);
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

    private async Task<string> StatusAsync(Guid request) => (string)(await Organization.ExecuteAsync(
        "SELECT status FROM org.work_orders WHERE id = $1", request))!;

    private async Task<object?> NumberAsync(Guid request) => await Organization.ExecuteAsync(
        "SELECT number FROM org.work_orders WHERE id = $1", request);

    private async Task<object?> DecidedAtAsync(Guid request) => await Organization.ExecuteAsync(
        "SELECT decided_at FROM org.work_orders WHERE id = $1", request);

    private async Task<long> CountStepsAsync(Guid request, string condition) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM org.request_approval_steps WHERE work_order_id = $1 AND {condition}", request))!;
}
