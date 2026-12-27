using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The control that somebody else makes after work was finished. Runs alone, because the worker takes the events of every
/// organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class LastControlTests(DatabaseFixture database, MailFixture mail)
    : FindingTestBase(database), IClassFixture<MailFixture>
{
    private const string Requested = "work_order.last_control_requested";

    private static readonly (HttpStatusCode, string) NotIndependent = (HttpStatusCode.Conflict, "control.not_independent");
    private static readonly (HttpStatusCode, string) AlreadyAssigned = (HttpStatusCode.Conflict, "control.already_assigned");

    /// <summary>The one who had no part in the work.</summary>
    private Person controller = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        controller = await SignInAsync("controller", Role.Technician);

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Fact]
    public async Task TheSameFinishOpensOneControlWhenItArrivesTwice()
    {
        var work = await FinishedAsync();

        await OpenAsync();
        await OpenAsync();
        await DeliverAsync();

        var control = Assert.Single(await HistoryAsync(work));
        Assert.Equal("Open", TextOf(control, "state"));
        Assert.True(control.GetProperty("canAssign").GetBoolean());
        Assert.Equal(work, control.GetProperty("work").GetProperty("id").GetGuid());
        Assert.Equal(1, await CountAsync("last_control.opened"));
    }

    [Fact]
    public async Task TwoWorkersOpenOneControl()
    {
        var work = await FinishedAsync();

        await Task.WhenAll(OpenAsync(), OpenAsync(), OpenAsync());

        Assert.Single(await HistoryAsync(work));
        Assert.Equal(1, await CountAsync("last_control.opened"));
    }

    [Fact]
    public async Task WorkWithoutTheDemandGetsNoControl()
    {
        var work = await FinishAsync(await StartedWorkAsync(await TwoQuestionsAsync()));

        await DeliverAsync();

        Assert.Empty(await HistoryAsync(work));
    }

    /// <summary>The finished work keeps its version, and the control takes the questions that are asked at the finish.</summary>
    [Fact]
    public async Task TheControlAsksTheNewestVersionAtTheFinish()
    {
        var control = await TwoQuestionsAsync();
        var work = await StartedAsync(await DemandingAsync(control));
        await PublishAsync(control, "Is it clean?");
        await FinishAsync(work);
        await PublishAsync(control, "Is it painted?");
        await DeliverAsync();

        Assert.Equal(2, Assert.Single(await HistoryAsync(work)).GetProperty("procedure").GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task AControlWithoutAFindingHasPassed()
    {
        var (work, control) = await OpenedAsync();

        await HandInControlAsync(await GiveAsync(control), isDry: true);

        var item = Assert.Single(await HistoryAsync(work));
        Assert.Equal("Passed", TextOf(item, "state"));
        Assert.Empty(item.GetProperty("findings").EnumerateArray());
        Assert.False(item.GetProperty("canAssign").GetBoolean());
        Assert.Empty(ItemsOf(await Planner.Client.ReadAsync("last-controls")));
    }

    [Fact]
    public async Task TheFailureThePreventionAndTheNewControlStandInOneHistory()
    {
        var (work, control) = await OpenedAsync();
        await HandInControlAsync(await GiveAsync(control));

        var finding = FindingOf(Assert.Single(await HistoryAsync(work)));
        await AssignFindingAsync(finding, Technician.Member);
        await CorrectAsync(Technician.Client, finding);
        await VerifyAsync(Planner.Client, finding);

        var history = await HistoryAsync(work);
        Assert.Equal(["Failed", "Open"], history.Select(item => TextOf(item, "state")));
        var correction = Assert.Single(history[0].GetProperty("findings")[0].GetProperty("corrections").EnumerateArray());
        Assert.Equal("Change it every year.", TextOf(correction, "prevention"));
        Assert.Equal(control, history[1].GetProperty("previousId").GetGuid());

        await HandInControlAsync(await GiveAsync(history[1].GetProperty("id").GetGuid()), isDry: true);

        Assert.Equal(["Failed", "Passed"], (await HistoryAsync(work)).Select(item => TextOf(item, "state")));
    }

    [Fact]
    public async Task AFailedControlStaysFailedAfterItsCorrection()
    {
        var (work, control) = await OpenedAsync();
        var inspection = await GiveAsync(control);
        await HandInControlAsync(inspection, isQuiet: false);
        var findings = (await HistoryAsync(work))[0].GetProperty("findings").EnumerateArray()
            .Select(finding => finding.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(2, findings.Count);

        foreach (var finding in findings)
        {
            // The new control waits for the last finding.
            Assert.Single(await HistoryAsync(work));
            await AssignFindingAsync(finding, Technician.Member);
            await CorrectAsync(Technician.Client, finding);
            await VerifyAsync(Planner.Client, finding);
        }

        var history = await HistoryAsync(work);
        Assert.Equal(["Failed", "Open"], history.Select(item => TextOf(item, "state")));
        Assert.Equal("HandedIn", TextOf(history[0].GetProperty("inspection"), "status"));

        // To open a finding again and to close it once more does not ask for a third control.
        Done(await Planner.Client.PostAsync(
            $"{Findings}/{findings[0]}/reopen",
            new { version = await FindingVersionAsync(findings[0]), reason = "It leaks again." }));
        await CorrectAsync(Technician.Client, findings[0]);
        await VerifyAsync(Planner.Client, findings[0]);
        Assert.Equal(["Failed", "Open"], (await HistoryAsync(work)).Select(item => TextOf(item, "state")));
    }

    [Fact]
    public async Task ACorrectionOfAFailedControlNeedsAPreventiveAction()
    {
        var (work, control) = await OpenedAsync();
        await HandInControlAsync(await GiveAsync(control));
        var finding = FindingOf(Assert.Single(await HistoryAsync(work)));
        await AssignFindingAsync(finding, Technician.Member);

        var refused = await Technician.Client.PostAsync(
            $"{Findings}/{finding}/correct",
            new { version = await FindingVersionAsync(finding), rootCause = "It was old.", correction = "New.", prevention = (string?)null });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "control.prevention_required"), refused.Refusal);
        await CorrectAsync(Technician.Client, finding);
    }

    [Fact]
    public async Task WhoeverHadAPartInTheWorkCannotMakeTheControl()
    {
        var (_, control) = await OpenedAsync();

        Assert.Equal(NotIndependent, (await TryGiveAsync(control, Technician.Member)).Refusal);
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "control.wrong_target"),
            (await TryGiveAsync(control, Planner.Member)).Refusal);
        Assert.Equal(Forbidden, (await TryGiveAsync(control, controller.Member, controller.Client)).Refusal);

        await GiveAsync(control);
        Assert.Equal(AlreadyAssigned, (await TryGiveAsync(control, controller.Member)).Refusal);
    }

    [Fact]
    public async Task WhoeverHadTheWorkBeforeCannotMakeTheControl()
    {
        var mate = await SignInAsync("mate", Role.Technician);
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = await DemandingAsync(await TwoQuestionsAsync()), number = 2 }),
            ("assignment", new { assigneeId = Technician.Member }));
        await AssignAsync(work, mate.Member);
        await ActAsync(mate.Client, work, "start");
        var submitted = await ActAsync(
            mate.Client, work, "submit", version => new { version, solution = "New seal." });
        Assert.True(submitted.Status == HttpStatusCode.OK, $"submit: {submitted.Status} {submitted.Body}");
        await DeliverAsync();
        var control = Assert.Single(await HistoryAsync(work)).GetProperty("id").GetGuid();

        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.time_entries WHERE work_order_id = $1 AND user_id = "
            + "(SELECT user_id FROM identity.memberships WHERE id = $2)", work, Technician.Member));
        Assert.Equal(NotIndependent, (await TryGiveAsync(control, Technician.Member)).Refusal);
        Assert.Equal(NotIndependent, (await TryGiveAsync(control, mate.Member)).Refusal);
        await GiveAsync(control);
    }

    [Fact]
    public async Task WhoeverCorrectedOrVerifiedAFindingOfTheWorkCannotMakeTheControl()
    {
        var corrector = await SignInAsync("corrector", Role.Technician);
        await Organization.GrantAsync(Planner.Member, Organization.FacilityId, Role.Technician);
        var work = await StartedAsync(await DemandingAsync(await TwoQuestionsAsync()));
        var finding = await WriteAtWorkAsync(Admin, work, "The cover is loose.");
        await AssignFindingAsync(finding, corrector.Member);
        await CorrectAsync(corrector.Client, finding);
        await VerifyAsync(Planner.Client, finding);
        await FinishAsync(work);
        await DeliverAsync();
        var control = Assert.Single(await HistoryAsync(work)).GetProperty("id").GetGuid();

        Assert.Equal(NotIndependent, (await TryGiveAsync(control, corrector.Member)).Refusal);
        Assert.Equal(NotIndependent, (await TryGiveAsync(control, Planner.Member)).Refusal);
        await GiveAsync(control);
    }

    /// <summary>What the type of work demands at its finish comes first. Work that is not finished asks for no control.</summary>
    [Fact]
    public async Task AFinishThatTheFieldRulesRefuseAsksForNoControl()
    {
        var rules = $"work-types/{WorkType}/field-rules";
        var saved = await Admin.PutAsync($"{rules}/draft", new
        {
            version = 0,
            conditions = new[]
            {
                new { id = Guid.NewGuid(), stage = "HandIn", kind = "SolutionNote", leastCharacters = "New seal.".Length },
            },
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await Admin.PostAsync(
            $"{rules}/publish", new { version = (await Admin.ReadAsync(rules)).GetProperty("version").GetInt32() });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
        var work = await StartedAsync(await DemandingAsync(await TwoQuestionsAsync()));

        var version = (await Technician.Client.ReadAsync($"work-orders/{work}")).GetProperty("version").GetInt32();
        var refused = await Technician.Client.PostAsync($"work-orders/{work}/submit", new { version, solution = "Done." });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "field_rule.solution_too_short"), refused.Refusal);
        await DeliverAsync();
        Assert.Empty(await HistoryAsync(work));
        await FinishAsync(work);
        await DeliverAsync();
        Assert.Single(await HistoryAsync(work));
    }

    [Fact]
    public async Task AfterACancelledInspectionSomebodyElseCanGetTheControl()
    {
        var (work, control) = await OpenedAsync();
        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(Planner.Client, await GiveAsync(control))).Status);

        Assert.Equal("Open", TextOf(Assert.Single(await HistoryAsync(work)), "state"));
        await GiveAsync(control);
    }

    [Fact]
    public async Task ReturnedWorkTakesItsControlAlongAndTheNextFinishAsksAgain()
    {
        var (work, control) = await OpenedAsync();
        var inspection = await GiveAsync(control);

        var returned = await ActAsync(
            Planner.Client, work, "return", version => new { version, reason = "The cover is missing." });
        Assert.Equal(HttpStatusCode.OK, returned.Status);

        var cancelled = Assert.Single(await HistoryAsync(work));
        Assert.Equal(("Cancelled", "The cover is missing."), (TextOf(cancelled, "state"), TextOf(cancelled, "cancelReason")));
        Assert.Equal("Cancelled", await Organization.ExecuteAsync("SELECT status FROM org.inspections WHERE id = $1", inspection));
        Assert.Equal(AlreadyAssigned, (await TryGiveAsync(control, controller.Member)).Refusal);

        await PassAsync(TimeSpan.FromMinutes(1));
        await FinishAsync(work);
        await DeliverAsync();
        Assert.Equal(["Cancelled", "Open"], (await HistoryAsync(work)).Select(item => TextOf(item, "state")));
    }

    /// <summary>The event can come late. Then the work that it is about does not exist any more as it was.</summary>
    [Fact]
    public async Task AFinishThatIsOverOpensNoControl()
    {
        var work = await FinishedAsync();
        await ActAsync(Planner.Client, work, "return", version => new { version, reason = "The cover is missing." });

        await DeliverAsync();

        Assert.Empty(await HistoryAsync(work));
    }

    [Fact]
    public async Task TheControlOfSensitiveWorkStaysWithItsTeams()
    {
        var category = (await Admin.PostAsync(
            "request-categories", new { name = $"Safe {Guid.NewGuid():N}", priority = "High" })).Id;
        var procedure = await DemandingAsync(await TwoQuestionsAsync());
        var work = await FinishAsync(await StartedAsync(procedure, category));
        await DeliverAsync();
        var control = Assert.Single(await HistoryAsync(work)).GetProperty("id").GetGuid();
        var inspection = await GiveAsync(control);

        var team = await CreateTeamAsync(Technician.Member, Planner.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category, team)).Status);

        Assert.Empty(ItemsOf(await Admin.ReadAsync("last-controls")));
        Assert.Equal(NotFound, (await TryGiveAsync(control, controller.Member, Admin)).Refusal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{work}/last-controls")).Refusal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"{Inspections}/{inspection}")).Refusal);
        Assert.Single(ItemsOf(await Planner.Client.ReadAsync("last-controls")));
    }

    [Fact]
    public async Task TheControlFollowsTheLimitOfItsWork()
    {
        var (work, control) = await OpenedAsync();
        var inspection = await GiveAsync(control);
        await HandInControlAsync(inspection);
        string[] addresses = [$"work-orders/{work}/last-controls", $"{Inspections}/{inspection}"];
        foreach (var address in addresses)
        {
            Assert.Equal(HttpStatusCode.OK, (await Planner.Client.GetAsync(address)).Status);
        }

        Assert.Single(ItemsOf(await Planner.Client.ReadAsync("last-controls")));

        await LimitToAsync(Planner.Member, "calibration");

        foreach (var address in addresses)
        {
            Assert.Equal(NotFound, (await Planner.Client.GetAsync(address)).Refusal);
        }

        Assert.Empty(ItemsOf(await Planner.Client.ReadAsync("last-controls")));
        Assert.Equal(NotFound, (await TryGiveAsync(control, controller.Member)).Refusal);
        Assert.Single(ItemsOf(await Admin.ReadAsync("last-controls")));
    }

    [Fact]
    public async Task NobodyOutsideTheLimitGetsAControl()
    {
        var (_, control) = await OpenedAsync();
        await LimitToAsync(controller.Member, "calibration");

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "control.wrong_target"),
            (await TryGiveAsync(control, controller.Member)).Refusal);
    }

    [Fact]
    public async Task NobodyOutsideTheTeamsSeesTheControlItsFindingOrItsResult()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = await CategoryAsync();
        var work = await FinishAsync(await StartedAsync(await DemandingAsync(await TwoQuestionsAsync()), category));
        await DeliverAsync();
        var control = Assert.Single(await HistoryAsync(work)).GetProperty("id").GetGuid();
        var inspection = await GiveAsync(control);
        await HandInControlAsync(inspection);
        var finding = FindingOf(Assert.Single(await HistoryAsync(work)));
        var other = await CreateWorkAsync(Technician.Member);
        var record = await RecordOfAsync(other, inspection);
        string[] addresses =
        [
            $"work-orders/{work}", $"work-orders/{work}/last-controls", $"{Inspections}/{inspection}", $"{Findings}/{finding}",
            $"compliance-documents?inspectionId={inspection}",
        ];
        foreach (var address in addresses)
        {
            Assert.Equal(HttpStatusCode.OK, (await Planner.Client.GetAsync(address)).Status);
        }

        Assert.True(await MayOpenAsync(Planner.Client));

        await HideAsync(category, handler);

        foreach (var person in new[] { Planner.Client, Admin })
        {
            foreach (var address in addresses)
            {
                Assert.Equal(NotFound, (await person.GetAsync(address)).Refusal);
            }

            Assert.Empty(ItemsOf(await person.ReadAsync("last-controls")));
            Assert.DoesNotContain(
                ItemsOf(await person.ReadAsync(Findings)), row => row.GetProperty("id").GetGuid() == finding);
            Assert.Equal(NotFound, (await TryGiveAsync(control, controller.Member, person)).Refusal);
            Assert.False(await MayOpenAsync(person));
        }

        foreach (var address in addresses)
        {
            Assert.Equal(HttpStatusCode.OK, (await handler.Client.GetAsync(address)).Status);
        }

        var seen = Assert.Single(
            (await handler.Client.ReadAsync($"work-orders/{work}/last-controls")).EnumerateArray());
        Assert.Equal(("Failed", finding), (TextOf(seen, "state"), FindingOf(seen)));
        Assert.True(await MayOpenAsync(handler.Client));

        async Task<bool> MayOpenAsync(OrganizationClient person) => Assert.Single(
            ItemsOf(await person.ReadAsync($"compliance-documents?workOrderId={other}")),
            row => row.GetProperty("id").GetGuid() == record).GetProperty("canOpen").GetBoolean();
    }

    [Fact]
    public async Task EachAnswerSaysThatItIsNoGuarantee()
    {
        var (work, control) = await OpenedAsync();
        const string Notice = "compliance.no_guarantee";

        Assert.Equal(Notice, TextOf(Assert.Single(ItemsOf(await Planner.Client.ReadAsync("last-controls"))), "notice"));
        Assert.Equal(Notice, TextOf((await TryGiveAsync(control, controller.Member)).Body, "notice"));
        Assert.Equal(Notice, TextOf(Assert.Single(await HistoryAsync(work)), "notice"));
    }

    private static Guid FindingOf(JsonElement control) =>
        Assert.Single(control.GetProperty("findings").EnumerateArray()).GetProperty("id").GetGuid();

    /// <summary>A procedure whose work asks for the other one after its finish.</summary>
    private async Task<Guid> DemandingAsync(Guid control)
    {
        var id = await TwoQuestionsAsync();
        var draft = (await Admin.ReadAsync($"procedures/{id}/draft")).GetProperty("definition");
        var saved = await Admin.PutAsync($"procedures/{id}/draft", new
        {
            version = await ProcedureVersionAsync(id),
            definition = new { sections = draft.GetProperty("sections"), lastControlProcedureId = control },
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await Admin.PostAsync($"procedures/{id}/publish", new { version = await ProcedureVersionAsync(id) });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
        return id;
    }

    private async Task<int> ProcedureVersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.procedures WHERE id = $1", id))!;

    private async Task<Guid> FinishedAsync() =>
        await FinishAsync(await StartedAsync(await DemandingAsync(await TwoQuestionsAsync())));

    /// <summary>Work with the second version of the procedure, which is the one that asks for a control.</summary>
    private async Task<Guid> StartedAsync(Guid demanding, Guid? category = null)
    {
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = demanding, number = 2 }), ("categoryId", category),
            ("assignment", new { assigneeId = Technician.Member }));
        await ActAsync(Technician.Client, work, "start");
        return work;
    }

    private async Task<Guid> FinishAsync(Guid work)
    {
        var submitted = await ActAsync(
            Technician.Client, work, "submit", version => new { version, solution = "New seal." });
        Assert.True(submitted.Status == HttpStatusCode.OK, $"submit: {submitted.Status} {submitted.Body}");
        return work;
    }

    private async Task<(Guid Work, Guid Control)> OpenedAsync()
    {
        var work = await FinishedAsync();
        await DeliverAsync();
        return (work, Assert.Single(await HistoryAsync(work)).GetProperty("id").GetGuid());
    }

    private async Task<Answer> TryGiveAsync(Guid control, Guid assignee, OrganizationClient? person = null) =>
        await (person ?? Planner.Client).PostAsync($"last-controls/{control}/assign", new
        {
            version = (int)(await Organization.ExecuteAsync("SELECT version FROM org.last_controls WHERE id = $1", control))!,
            assigneeId = assignee,
        });

    /// <summary>A record of open work that names the form of a control.</summary>
    private async Task<Guid> RecordOfAsync(Guid work, Guid inspection) => (Guid)(await Organization.ExecuteAsync(
        "INSERT INTO org.compliance_documents (tenant_id, id, work_order_id, number, snapshot, form_ids, finding_ids, "
        + "approved_by, approved_at, requested_at) SELECT tenant_id, gen_random_uuid(), id, 1, '{}', ARRAY[$2::uuid], '{}', "
        + "created_by, now(), now() FROM org.work_orders WHERE id = $1 RETURNING id", work, inspection))!;

    /// <summary>Gives the control to the independent person, who starts it.</summary>
    private async Task<Guid> GiveAsync(Guid control)
    {
        var given = await TryGiveAsync(control, controller.Member);
        Assert.True(given.Status == HttpStatusCode.OK, $"assign: {given.Status} {given.Body}");
        var inspection = given.Body.GetProperty("inspection").GetProperty("id").GetGuid();
        var started = await StepAsync(controller.Client, inspection, "start");
        Assert.True(started.Status == HttpStatusCode.OK, $"start: {started.Status} {started.Body}");
        return inspection;
    }

    /// <summary>The controller answers both questions and hands the control in.</summary>
    private async Task HandInControlAsync(Guid inspection, bool isDry = false, bool isQuiet = true)
    {
        foreach (var (field, value) in new[] { (Seal, isDry), (Noise, isQuiet) })
        {
            var saved = await AnswerAsync(controller.Client, inspection, field, 0, YesNo(field, value));
            Assert.True(saved.Status == HttpStatusCode.OK, $"answer: {saved.Status} {saved.Body}");
        }

        var handedIn = await StepAsync(controller.Client, inspection, "submit");
        Assert.True(handedIn.Status == HttpStatusCode.OK, $"submit: {handedIn.Status} {handedIn.Body}");
    }

    private async Task<IReadOnlyList<JsonElement>> HistoryAsync(Guid work) =>
        [.. (await Planner.Client.ReadAsync($"work-orders/{work}/last-controls")).EnumerateArray()];

    private async Task<int> CountAsync(string action) => (int)(await Organization.ExecuteAsync(
        "SELECT count(*)::int FROM platform.audit_events WHERE tenant_id = $1 AND action = $2", Organization.Id, action))!;

    /// <summary>Hands the event to its consumer without the mark that it was delivered, as if it had arrived once more.</summary>
    private async Task OpenAsync()
    {
        await using var worker = CreateWorker();
        await using var scope = worker.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var consumer = Assert.Single(
            scope.ServiceProvider.GetServices<IOutboxConsumer>(), candidate => candidate.EventType == Requested);
        await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(Organization.Id, null), async token =>
            {
                var message = await context.Outbox.AsNoTracking().SingleAsync(row => row.Type == Requested, token);
                await consumer.HandleAsync(message, token);
                return await context.SaveChangesAsync(token);
            }, Token);
    }

    private async Task DeliverAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddOutboxProcessing()
        .BuildServiceProvider(validateScopes: true);
}
