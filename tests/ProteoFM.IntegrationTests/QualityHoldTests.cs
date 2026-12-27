using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A batch whose inspection failed waits for a quality decision.</summary>
public sealed class QualityHoldTests(DatabaseFixture database) : FindingTestBase(database)
{
    private const string Holds = "quality-holds";
    private const string IsolationTitle = "Set the batch apart";

    private static readonly Guid Batch = new("00000200-0000-0000-0000-000000000021");
    private static readonly Guid Product = new("00000200-0000-0000-0000-000000000022");

    private static readonly (HttpStatusCode, string) Decided = (HttpStatusCode.Conflict, "quality_hold.decided");
    private static readonly (HttpStatusCode, string) NotIsolated = (HttpStatusCode.Conflict, "quality_hold.not_isolated");

    [Fact]
    public async Task AFailedCheckOpensACaseWithTheWorkAndTheQueue()
    {
        var hold = await HeldAsync();

        var item = Assert.Single(await QueueAsync());
        var work = IsolationOf(item);
        var details = await Admin.ReadAsync($"{Holds}/{hold}");

        Assert.Equal(("Open", "Milk", "B-7"), (TextOf(item, "state"), TextOf(item, "product"), TextOf(item, "batch")));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("isolation").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("decision").ValueKind);
        var isolation = await Admin.ReadAsync($"work-orders/{work}");
        Assert.Contains(IsolationTitle, isolation.GetRawText(), StringComparison.Ordinal);
        Assert.Contains("B-7", isolation.GetRawText(), StringComparison.Ordinal);
        var finding = Assert.Single(details.GetProperty("findings").EnumerateArray());
        Assert.Equal(JsonValueKind.Object, finding.GetProperty("correctiveWork").ValueKind);
        Assert.NotEqual(work, WorkOf(finding.GetProperty("correctiveWork")));
    }

    [Fact]
    public async Task OnlyAQualityDecisionLiftsTheHold()
    {
        var hold = await HeldAsync();
        var quality = await SignInAsync("quality", Role.FacilityAdmin);

        var early = await DecideAsync(quality.Client, hold, "Released");
        var isolated = await ConfirmAsync(Planner.Client, hold);
        var afterIsolation = TextOf(Assert.Single(await QueueAsync()), "state");
        var byPlanner = await DecideAsync(Planner.Client, hold, "Released");
        var byTechnician = await DecideAsync(Technician.Client, hold, "Released");
        var unexplained = await quality.Client.PostAsync($"{Holds}/{hold}/decide", new { outcome = "Released", reason = " " });
        var released = await DecideAsync(quality.Client, hold, "Released");

        Assert.Equal(NotIsolated, early.Refusal);
        Assert.Equal(HttpStatusCode.OK, isolated.Status);
        Assert.Equal("Open", afterIsolation);
        Assert.Equal(Forbidden, byPlanner.Refusal);
        Assert.Equal(Forbidden, byTechnician.Refusal);
        Assert.Equal("required", CodeOf(unexplained, "reason"));
        var item = released.Body.GetProperty("hold");
        Assert.Equal("Released", TextOf(item, "state"));
        Assert.Equal("inspection.no_safety_decision", TextOf(released.Body, "notice"));
        Assert.Equal("Shelf 4", TextOf(item.GetProperty("isolation"), "place"));
        Assert.Equal(Planner.Email, TextOf(item.GetProperty("isolation"), "confirmedByName"));
        Assert.Equal(quality.Email, TextOf(item.GetProperty("decision"), "decidedByName"));
        Assert.Empty(await QueueAsync());
        Assert.Equal(Decided, (await DecideAsync(quality.Client, hold, "Rejected")).Refusal);
    }

    [Fact]
    public async Task ClosingTheWorkReleasesNothing()
    {
        var hold = await HeldAsync();
        var isolation = IsolationOf(Assert.Single(await QueueAsync()));
        var finding = Assert.Single((await Admin.ReadAsync($"{Holds}/{hold}")).GetProperty("findings").EnumerateArray());

        await FinishWorkAsync(isolation);
        await FinishWorkAsync(WorkOf(finding.GetProperty("correctiveWork")));

        var item = Assert.Single(await QueueAsync());
        Assert.Equal("Open", TextOf(item, "state"));
        Assert.Equal("Closed", TextOf(item.GetProperty("isolationWork"), "status"));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("isolation").ValueKind);
        Assert.Equal(NotIsolated, (await DecideAsync(Admin, hold, "Released")).Refusal);
    }

    [Fact]
    public async Task ARepeatedEventMakesOneCase()
    {
        var inspection = await FilledAsync(await RuledAsync());
        var body = new { version = await InspectionVersionAsync(inspection) };
        var path = $"{Inspections}/{inspection}/submit";

        var first = await Technician.Client.PostAsync(path, body, "one-hand-in");
        var replayed = await Technician.Client.PostAsync(path, body, "one-hand-in");
        var second = await StepAsync(Technician.Client, inspection, "submit");

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), replayed.Refusal);
        Assert.Equal(HttpStatusCode.Conflict, second.Status);
        Assert.Single(await QueueAsync());
        Assert.Equal(1L, await CountWorkAsync(IsolationTitle));
    }

    [Fact]
    public async Task TwoHandInsAtOnceMakeOneCase()
    {
        var inspection = await FilledAsync(await RuledAsync());
        var body = new { version = await InspectionVersionAsync(inspection) };

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(
            _ => Technician.Client.PostAsync($"{Inspections}/{inspection}/submit", body)));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Single(await QueueAsync());
        Assert.Equal(1L, await CountWorkAsync(IsolationTitle));
    }

    /// <summary>A batch that is not used needs no confirmed isolation, and the isolation is confirmed once.</summary>
    [Fact]
    public async Task ABatchCanBeRejectedAtOnce()
    {
        var first = await HeldAsync();
        var rejected = await DecideAsync(Admin, first, "Rejected");
        var late = await ConfirmAsync(Planner.Client, first);
        var second = await HeldAsync();
        await ConfirmAsync(Planner.Client, second);
        var again = await ConfirmAsync(Planner.Client, second);

        Assert.Equal("Rejected", TextOf(rejected.Body.GetProperty("hold"), "state"));
        Assert.Equal(Decided, late.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "quality_hold.already_isolated"), again.Refusal);
        Assert.Equal(first, Assert.Single(await QueueAsync("Rejected")).GetProperty("id").GetGuid());
        Assert.Empty(await QueueAsync("Released"));
    }

    /// <summary>Whoever gets the work confirms what they saw. Another technician does not.</summary>
    [Fact]
    public async Task TheAssigneeOfTheWorkConfirmsTheIsolation()
    {
        var hold = await HeldAsync();
        var worker = await SignInAsync("worker", Role.Technician);
        var before = await ConfirmAsync(worker.Client, hold);
        var byInspector = await ConfirmAsync(Technician.Client, hold);

        await AssignAsync(IsolationOf(Assert.Single(await QueueAsync())), worker.Member);

        Assert.Equal(HttpStatusCode.NotFound, before.Status);
        Assert.Equal(Forbidden, byInspector.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ConfirmAsync(worker.Client, hold)).Status);
    }

    [Fact]
    public async Task WithoutARuleOrAFailureNothingIsHeld()
    {
        var unruled = await FilledAsync(await CheckedBatchAsync());
        Done(await StepAsync(Technician.Client, unruled, "submit"));
        var passed = await FilledAsync(await RuledAsync(), isDry: true);
        Done(await StepAsync(Technician.Client, passed, "submit"));
        var minor = await FilledAsync(await RuledAsync(), isDry: true, isQuiet: false);
        Done(await StepAsync(Technician.Client, minor, "submit"));

        Assert.Empty(await QueueAsync());

        var every = await FilledAsync(await RuledAsync("EveryFailure"), isDry: true, isQuiet: false);
        Done(await StepAsync(Technician.Client, every, "submit"));
        Assert.Single(await QueueAsync());
    }

    /// <summary>A batch that nobody named is held too, and the case says that the name is missing.</summary>
    [Fact]
    public async Task AMissingBatchIsShownAsMissing()
    {
        var inspection = await OwnAsync(await RuledAsync());
        await HandInAsync(inspection);

        var item = Assert.Single(await QueueAsync());

        Assert.Equal(JsonValueKind.Null, item.GetProperty("batch").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("product").ValueKind);
    }

    [Fact]
    public async Task TheRuleNamesQuestionsOfTheProcedure()
    {
        var procedure = await CheckedBatchAsync();
        var path = $"procedures/{procedure}/hold-rule";

        Assert.Equal((0, "Never"), RuleOf(await Admin.ReadAsync(path)));
        Assert.Equal("not_supported", CodeOf(await SetRuleAsync(procedure, 0, "CriticalOnly", batch: Seal), "batchFieldId"));
        Assert.Equal(
            "not_supported", CodeOf(await SetRuleAsync(procedure, 0, "CriticalOnly", product: Noise), "productFieldId"));
        Assert.Equal("required", CodeOf(await SetRuleAsync(procedure, 0, "CriticalOnly", title: ""), "isolationTitle"));
        Assert.Equal(HttpStatusCode.OK, (await SetRuleAsync(procedure, 0, "CriticalOnly")).Status);
        Assert.Equal(Outdated, (await SetRuleAsync(procedure, 0, "Never")).Refusal);
        Assert.Equal((1, "CriticalOnly"), RuleOf(await Admin.ReadAsync(path)));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"procedures/{Guid.NewGuid()}/hold-rule")).Status);
        Assert.Equal(Forbidden, (await Planner.Client.GetAsync(path)).Refusal);
        Assert.Equal(Forbidden, (await SetRuleAsync(procedure, 1, "Never", person: Planner.Client)).Refusal);
    }

    [Fact]
    public async Task ACaseOfSensitiveWorkStaysWithItsTeams()
    {
        var work = await SensitiveWorkAsync(Planner, await RuledAsync());
        var inspection = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await HandInAsync(inspection);

        var hold = Assert.Single(ItemsOf(await Planner.Client.ReadAsync(Holds))).GetProperty("id").GetGuid();

        Assert.Empty(await QueueAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Holds}/{hold}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await DecideAsync(Admin, hold, "Rejected")).Status);
        Assert.Equal(0, (await Admin.ReadAsync($"work-orders?search={Uri.EscapeDataString(IsolationTitle)}"))
            .GetProperty("total").GetInt32());
    }

    /// <summary>The case is there for whoever sees its inspection. The works that hang on it are not named (ADR-0054).</summary>
    [Fact]
    public async Task ACaseDoesNotNameWorkOutsideTheLimitOfTheReader()
    {
        var hold = await HeldAsync();
        var before = Assert.Single(ItemsOf(await Planner.Client.ReadAsync(Holds)));
        Assert.Equal(JsonValueKind.Object, before.GetProperty("isolationWork").ValueKind);

        await LimitToAsync(Planner.Member, "inspection");

        var listed = Assert.Single(ItemsOf(await Planner.Client.ReadAsync(Holds)));
        var details = await Planner.Client.ReadAsync($"{Holds}/{hold}");
        var result = await Planner.Client.ReadAsync($"inspections/{before.GetProperty("inspectionId").GetGuid()}/result");
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("isolationWork").ValueKind);
        Assert.Equal(JsonValueKind.Null, details.GetProperty("hold").GetProperty("isolationWork").ValueKind);
        var finding = Assert.Single(details.GetProperty("findings").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, finding.GetProperty("correctiveWork").ValueKind);
        var shown = Assert.Single(result.GetProperty("findings").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("item").GetProperty("correctiveWork").ValueKind);
        Assert.Equal(JsonValueKind.Object, Assert.Single(await QueueAsync()).GetProperty("isolationWork").ValueKind);
    }

    [Fact]
    public async Task ACaseOfWorkOutsideTheLimitIsHidden()
    {
        var inspection = await OfWorkAsync(await RuledAsync());
        await HandInAsync(inspection);
        var hold = Assert.Single(ItemsOf(await Planner.Client.ReadAsync(Holds))).GetProperty("id").GetGuid();

        await LimitToAsync(Planner.Member, "calibration");

        Assert.Empty(ItemsOf(await Planner.Client.ReadAsync(Holds)));
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.Client.GetAsync($"{Holds}/{hold}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await ConfirmAsync(Planner.Client, hold)).Status);
        Assert.Single(await QueueAsync());
    }

    /// <summary>The inspector still sees the case, because it came from their own inspection.</summary>
    [Fact]
    public async Task NobodyConfirmsAnIsolationWhoseWorkANewLimitHides()
    {
        var hold = await HeldAsync();
        await AssignAsync(IsolationOf(Assert.Single(await QueueAsync())), Technician.Member);
        Assert.True(Assert.Single(ItemsOf(await Technician.Client.ReadAsync(Holds))).GetProperty("mayConfirmIsolation").GetBoolean());

        await LimitToAsync(Technician.Member, "inspection");

        Assert.False(Assert.Single(ItemsOf(await Technician.Client.ReadAsync(Holds))).GetProperty("mayConfirmIsolation").GetBoolean());
        Assert.Equal(Forbidden, (await ConfirmAsync(Technician.Client, hold)).Refusal);
    }

    private static Guid WorkOf(JsonElement work) => work.GetProperty("details").GetProperty("workOrderId").GetGuid();

    private static Guid IsolationOf(JsonElement hold) => WorkOf(hold.GetProperty("isolationWork"));

    private static (int, string?) RuleOf(JsonElement rule) =>
        (rule.GetProperty("version").GetInt32(), TextOf(rule, "trigger"));

    private static Task<Answer> ConfirmAsync(OrganizationClient person, Guid hold) =>
        person.PostAsync($"{Holds}/{hold}/confirm-isolation", new { place = "Shelf 4", note = "Behind the red line." });

    private static Task<Answer> DecideAsync(OrganizationClient person, Guid hold, string outcome) =>
        person.PostAsync($"{Holds}/{hold}/decide", new { outcome, reason = "The second sample was measured again." });

    private Task<Guid> CheckedBatchAsync() => PublishedWithAsync(
        new { type = "yesNo", id = Seal, phase = "Work", label = "Is the seal dry?", isRequired = true, isCritical = true },
        new { type = "yesNo", id = Noise, phase = "Work", label = "Is it quiet?", isRequired = true },
        new { type = "barcode", id = Batch, phase = "Work", label = "Batch" },
        new { type = "text", id = Product, phase = "Work", label = "Product" });

    private async Task<Guid> RuledAsync(string trigger = "CriticalOnly")
    {
        var procedure = await CheckedBatchAsync();
        var saved = await SetRuleAsync(procedure, 0, trigger);
        Assert.True(saved.Status == HttpStatusCode.OK, $"rule: {saved.Status} {saved.Body}");
        return procedure;
    }

    private Task<Answer> SetRuleAsync(
        Guid procedure, int version, string trigger, Guid? batch = null, Guid? product = null, string title = IsolationTitle,
        OrganizationClient? person = null) => (person ?? Admin).PutAsync($"procedures/{procedure}/hold-rule", new
        {
            version,
            trigger,
            batchFieldId = batch ?? Batch,
            productFieldId = product ?? Product,
            isolationTitle = title,
        });

    /// <summary>An inspection with every answer, ready to be handed in.</summary>
    private async Task<Guid> FilledAsync(Guid procedure, bool isDry = false, bool isQuiet = true)
    {
        var id = await OwnAsync(procedure);
        await AnswerAsync(id, YesNo(Seal, isDry), Seal);
        await AnswerAsync(id, YesNo(Noise, isQuiet), Noise);
        await AnswerAsync(id, new { type = "text", fieldId = Batch, value = "B-7" }, Batch);
        await AnswerAsync(id, new { type = "text", fieldId = Product, value = "Milk" }, Product);
        return id;
    }

    /// <summary>A batch on hold after a critical failure.</summary>
    private async Task<Guid> HeldAsync()
    {
        var inspection = await FilledAsync(await RuledAsync());
        Done(await StepAsync(Technician.Client, inspection, "submit"));
        return Assert.Single(ItemsOf(await Admin.ReadAsync($"{Holds}?inspectionId={inspection}"))).GetProperty("id").GetGuid();
    }

    private async Task<IReadOnlyList<JsonElement>> QueueAsync(string state = "Open") =>
        ItemsOf(await Admin.ReadAsync($"{Holds}?state={state}"));

    private async Task FinishWorkAsync(Guid work)
    {
        await AssignAsync(work, Technician.Member);
        await ActAsync(Technician.Client, work, "start");
        await ActAsync(Technician.Client, work, "submit", version => new { version, solution = "The batch stands apart." });
        await ActAsync(Planner.Client, work, "close");
    }

    private async Task<long> CountWorkAsync(string title) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.work_orders WHERE tenant_id = $1 AND title = $2", Organization.Id, title))!;
}
