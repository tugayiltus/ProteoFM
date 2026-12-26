using System.Net;
using System.Text.Json;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A finding has one corrective work, whoever asks for it and however often.</summary>
public sealed class CorrectiveWorkTests(DatabaseFixture database) : FindingTestBase(database)
{
    [Fact]
    public async Task TwoPressesMakeOneWork()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);

        var pressed = await Task.WhenAll(
            CreateOrderAsync(Admin, id), CreateOrderAsync(Planner.Client, id), CreateOrderAsync(Admin, id));
        var later = await CreateOrderAsync(Planner.Client, id);

        Assert.All(pressed, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        var work = Assert.Single(pressed.Append(later).Select(OrderOf).Distinct());
        Assert.Equal(1L, await CountMadeAsync());
        var made = await WorkAsync(work!.Value);
        Assert.Equal("Is the seal dry?", TextOf(made.GetProperty("item"), "title"));
        Assert.Equal("VeryHigh", TextOf(made.GetProperty("item"), "priority"));
    }

    [Fact]
    public async Task TheSameKeyMakesOneWork()
    {
        var id = await WrittenAsync();
        var key = Guid.NewGuid().ToString();

        var first = await Admin.PostAsync($"{Findings}/{id}/create-order", new { }, key);
        var second = await Admin.PostAsync($"{Findings}/{id}/create-order", new { }, key);

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), second.Refusal);
        Assert.Equal(1L, await CountMadeAsync());
    }

    [Fact]
    public async Task WithoutARuleNothingIsMade()
    {
        var rule = await Admin.ReadAsync("finding-rule");

        var (_, id) = await CriticalFindingAsync();

        Assert.Equal("Never", TextOf(rule, "automaticWork"));
        Assert.Null(OrderOf(new Answer(HttpStatusCode.OK, await ReadFindingAsync(id))));
        Assert.Equal(0L, await CountMadeAsync());
    }

    [Fact]
    public async Task TheRuleAndTheButtonMakeOneWork()
    {
        await SetRuleAsync(0, "EveryFailure");
        var inspection = await OwnAsync(await TwoQuestionsAsync());

        await HandInAsync(inspection, isDry: false, isQuiet: false);

        var findings = await FindingsOfAsync(inspection);
        Assert.Equal(2L, await CountMadeAsync());
        foreach (var finding in findings)
        {
            var id = finding.GetProperty("id").GetGuid();
            var made = finding.GetProperty("correctiveWork").GetProperty("details").GetProperty("workOrderId").GetGuid();
            Assert.Equal(made, OrderOf(await CreateOrderAsync(Planner.Client, id)));
        }

        Assert.Equal(2L, await CountMadeAsync());
    }

    [Fact]
    public async Task TheRuleCanTakeCriticalFailuresOnly()
    {
        await SetRuleAsync(0, "CriticalOnly");
        var inspection = await OwnAsync(await TwoQuestionsAsync());

        await HandInAsync(inspection, isDry: false, isQuiet: false);

        var withWork = Assert.Single(
            await FindingsOfAsync(inspection), row => row.GetProperty("correctiveWork").ValueKind != JsonValueKind.Null);
        Assert.True(withWork.GetProperty("isCriticalQuestion").GetBoolean());
        await SetRuleAsync(1, "Never");
        await CriticalFindingAsync();
        Assert.Equal(1L, await CountMadeAsync());
    }

    [Fact]
    public async Task OnlyAnAdministratorSetsTheRule()
    {
        var body = new { version = 0, automaticWork = "EveryFailure" };

        Assert.Equal(Forbidden, (await Planner.Client.PutAsync("finding-rule", body)).Refusal);
        Assert.Equal(Forbidden, (await Technician.Client.GetAsync("finding-rule")).Refusal);
        await SetRuleAsync(0, "EveryFailure");
        Assert.Equal(Outdated, (await Admin.PutAsync("finding-rule", body)).Refusal);
    }

    [Fact]
    public async Task ATechnicianMakesNoWork()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);

        Assert.Equal(Forbidden, (await CreateOrderAsync(Technician.Client, id)).Refusal);
    }

    [Fact]
    public async Task TheCorrectionWaitsForItsWork()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);
        var work = OrderOf(await CreateOrderAsync(Admin, id))!.Value;

        var early = await TryCorrectAsync(Technician.Client, id);
        await ActAsync(Technician.Client, work, "start");
        await ActAsync(Technician.Client, work, "submit", version => new { version, solution = "New seal." });
        var corrected = await CorrectAsync(Technician.Client, id);

        Assert.Equal((HttpStatusCode.Conflict, "finding.order_open"), early.Refusal);
        Assert.Equal("AwaitingVerification", StateOf(corrected));
    }

    [Fact]
    public async Task ReturnedWorkKeepsTheFindingOpen()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);
        var work = OrderOf(await CreateOrderAsync(Admin, id))!.Value;
        await ActAsync(Technician.Client, work, "start");
        await ActAsync(Technician.Client, work, "submit", version => new { version, solution = "New seal." });
        await CorrectAsync(Technician.Client, id);
        await ActAsync(Admin, work, "return", version => new { version, reason = "It still leaks." });

        var early = await TryVerifyAsync(Planner.Client, id);
        var failed = await VerifyAsync(Planner.Client, id, passed: false);

        Assert.Equal((HttpStatusCode.Conflict, "finding.order_open"), early.Refusal);
        Assert.Equal("Reopened", StateOf(failed));
    }

    [Fact]
    public async Task WhoeverHasTheWorkSeesTheFinding()
    {
        var id = await WrittenAsync();
        var mechanic = await SignInAsync("mech", Role.Technician);
        var work = OrderOf(await CreateOrderAsync(Admin, id))!.Value;

        var before = await mechanic.Client.GetAsync($"{Findings}/{id}");
        await AssignAsync(work, mechanic.Member);

        Assert.Equal(NotFound, before.Refusal);
        Assert.Equal(id, (await mechanic.Client.ReadAsync($"{Findings}/{id}")).GetProperty("id").GetGuid());
    }

    private async Task SetRuleAsync(int version, string automaticWork)
    {
        var saved = await Admin.PutAsync("finding-rule", new { version, automaticWork });
        Assert.True(saved.Status == HttpStatusCode.OK, $"rule: {saved.Status} {saved.Body}");
    }

    /// <summary>The work in this organization. The inspections of these tests stand alone.</summary>
    private async Task<long> CountMadeAsync() => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.work_orders WHERE tenant_id = $1", Organization.Id))!;
}
