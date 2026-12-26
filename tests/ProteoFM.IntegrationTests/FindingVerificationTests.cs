using System.Net;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A finding closes only when somebody without a part in the correction has seen it.</summary>
public sealed class FindingVerificationTests(DatabaseFixture database) : FindingTestBase(database)
{
    private static readonly (HttpStatusCode, string) NotIndependent = (HttpStatusCode.Forbidden, "finding.not_independent");

    [Fact]
    public async Task WhoeverCorrectedCannotVerify()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);
        await CorrectAsync(Planner.Client, id);

        var own = await TryVerifyAsync(Planner.Client, id);
        var technician = await TryVerifyAsync(Technician.Client, id);
        var ownView = await Planner.Client.ReadAsync($"{Findings}/{id}");
        var other = await VerifyAsync(Admin, id);

        Assert.Equal(NotIndependent, own.Refusal);
        Assert.Equal(Forbidden, technician.Refusal);
        Assert.False(ownView.GetProperty("canVerify").GetBoolean());
        Assert.Equal("Closed", StateOf(other));
    }

    [Fact]
    public async Task ACorrectionOfAnEarlierRoundCountsToo()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);
        await CorrectAsync(Planner.Client, id);
        await VerifyAsync(Admin, id, passed: false);
        await CorrectAsync(Technician.Client, id);

        Assert.Equal(NotIndependent, (await TryVerifyAsync(Planner.Client, id)).Refusal);
    }

    [Fact]
    public async Task WhoeverIsResponsibleCannotVerify()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Planner.Member);
        await CorrectAsync(Admin, id);

        Assert.Equal(NotIndependent, (await TryVerifyAsync(Planner.Client, id)).Refusal);
    }

    [Fact]
    public async Task WhoeverDidTheWorkCannotVerify()
    {
        var (_, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);
        var work = OrderOf(await CreateOrderAsync(Admin, id))!.Value;
        var worker = await SignInAsync("both", Role.Technician);
        await AssignAsync(work, worker.Member);
        await ActAsync(worker.Client, work, "start");
        await ActAsync(worker.Client, work, "submit", version => new { version, solution = "New seal." });
        await CorrectAsync(Technician.Client, id);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Planner' WHERE membership_id = $1", worker.Member);

        Assert.Equal(NotIndependent, (await TryVerifyAsync(worker.Client, id)).Refusal);
        Assert.Equal("Closed", StateOf(await VerifyAsync(Planner.Client, id)));
    }

    [Fact]
    public async Task AFailedVerificationReopensItAndKeepsTheRecord()
    {
        var (_, id) = await CorrectedFindingAsync();

        var failed = await VerifyAsync(Admin, id, passed: false);
        await CorrectAsync(Technician.Client, id, "Another seal.");
        var passed = await VerifyAsync(Planner.Client, id);

        Assert.Equal("Reopened", StateOf(failed));
        Assert.Equal("Closed", StateOf(passed));
        Assert.Equal(
            ["Another seal.", "New seal."],
            passed.Body.GetProperty("corrections").EnumerateArray().Select(row => TextOf(row, "correction")));
        var decisions = passed.Body.GetProperty("verifications").EnumerateArray().ToList();
        Assert.Equal(["Passed", "Failed"], decisions.Select(row => TextOf(row, "outcome")));
        Assert.All(decisions, row => Assert.Equal("Looked at it.", TextOf(row, "reason")));
        Assert.Equal(
            [
                "finding.verified", "finding.corrected", "finding.verification_failed", "finding.corrected",
                "finding.assigned", "finding.created",
            ],
            ItemsOf(await Admin.ReadAsync($"{Findings}/{id}/history")).Select(row => TextOf(row, "action")));
    }

    [Fact]
    public async Task ACriticalFindingKeepsTheInspectionFromConforming()
    {
        var (inspection, id) = await CriticalFindingAsync();
        var states = new List<bool> { await ConformsAsync(inspection) };
        await AssignFindingAsync(id, Technician.Member);
        await CorrectAsync(Technician.Client, id);
        states.Add(await ConformsAsync(inspection));
        await VerifyAsync(Admin, id);
        states.Add(await ConformsAsync(inspection));
        Done(await Admin.PostAsync(
            $"{Findings}/{id}/reopen", new { version = await FindingVersionAsync(id), reason = "It leaks again." }));
        states.Add(await ConformsAsync(inspection));

        Assert.Equal([false, false, true, false], states);
    }

    [Fact]
    public async Task AFindingThatIsNotCriticalLeavesTheResult()
    {
        var inspection = await OwnAsync(await TwoQuestionsAsync());
        await HandInAsync(inspection, isDry: true, isQuiet: false);
        var id = Assert.Single(await FindingsOfAsync(inspection)).GetProperty("id").GetGuid();

        var before = await ConformsAsync(inspection);
        Done(await TryAssignFindingAsync(Admin, id, Technician.Member, severity: "Critical"));

        Assert.True(before);
        Assert.False(await ConformsAsync(inspection));
    }

    [Fact]
    public async Task ReopeningNeedsAReasonAndAClosedFinding()
    {
        var (_, id) = await CorrectedFindingAsync();
        var path = $"{Findings}/{id}/reopen";

        var early = await Admin.PostAsync(path, new { version = await FindingVersionAsync(id), reason = "No." });
        await VerifyAsync(Admin, id);
        var silent = await Admin.PostAsync(path, new { version = await FindingVersionAsync(id), reason = " " });
        var technician = await Technician.Client.PostAsync(
            path, new { version = await FindingVersionAsync(id), reason = "No." });
        var reopened = Done(await Admin.PostAsync(
            path, new { version = await FindingVersionAsync(id), reason = "It leaks again." }));

        Assert.Equal(WrongState, early.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), silent.Refusal);
        Assert.Equal(Forbidden, technician.Refusal);
        Assert.Equal("Reopened", StateOf(reopened));
        Assert.Equal("It leaks again.", TextOf(reopened.Body.GetProperty("verifications")[0], "reason"));
    }

    [Fact]
    public async Task TwoVerdictsCountOnce()
    {
        var (_, id) = await CorrectedFindingAsync();
        var version = await FindingVersionAsync(id);

        var sent = await Task.WhenAll(
            Admin.PostAsync($"{Findings}/{id}/verify", new { version, passed = true, reason = "Dry." }),
            Planner.Client.PostAsync($"{Findings}/{id}/verify", new { version, passed = false, reason = "Wet." }));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(Outdated, Assert.Single(sent, answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Single((await ReadFindingAsync(id)).GetProperty("verifications").EnumerateArray());
    }

    private async Task<bool> ConformsAsync(Guid inspection) =>
        (await Admin.ReadAsync($"{Inspections}/{inspection}")).GetProperty("item").GetProperty("isConforming").GetBoolean();
}
