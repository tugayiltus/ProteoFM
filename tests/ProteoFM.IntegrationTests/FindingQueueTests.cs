using System.Net;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The lists of findings that somebody works through, and who sees them.</summary>
public sealed class FindingQueueTests(DatabaseFixture database) : FindingTestBase(database)
{
    [Fact]
    public async Task EachStateHasItsQueue()
    {
        var late = await WrittenAsync("Late.");
        await AssignFindingAsync(late, Technician.Member);
        var closedLate = await WrittenAsync("Closed late.");
        await AssignFindingAsync(closedLate, Technician.Member);
        await PassAsync(TimeSpan.FromDays(4));
        await CorrectAsync(Technician.Client, closedLate);
        await VerifyAsync(Planner.Client, closedLate);
        var open = await WrittenAsync("Open.");
        var waiting = await WrittenAsync("Waiting.");
        await AssignFindingAsync(waiting, Technician.Member);
        await CorrectAsync(Technician.Client, waiting);

        // The correction was in time. How long the verification takes does not matter.
        var inTime = await WrittenAsync("In time.");
        await AssignFindingAsync(inTime, Technician.Member, Api.Clock.GetUtcNow().AddMinutes(30));
        await CorrectAsync(Technician.Client, inTime);
        await PassAsync(TimeSpan.FromHours(1));
        await VerifyAsync(Planner.Client, inTime);

        Assert.Equal([open, late], await IdsAsync("state=Open"));
        Assert.Equal([late], await IdsAsync("state=Overdue"));
        Assert.Equal([waiting], await IdsAsync("state=AwaitingVerification"));
        Assert.Equal([inTime, closedLate], await IdsAsync("state=Closed"));
        Assert.Equal([inTime], await IdsAsync("state=ClosedInTime"));
        Assert.Equal([closedLate], await IdsAsync("state=Closed&page=2&pageSize=1"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync($"{Findings}?state=99")).Status);
    }

    [Fact]
    public async Task AFacilityAndAProcedureNarrowAQueue()
    {
        var procedure = await TwoQuestionsAsync();
        var inspection = await OwnAsync(procedure);
        await HandInAsync(inspection);
        var failed = Assert.Single(await FindingsOfAsync(inspection)).GetProperty("id").GetGuid();
        var written = await WrittenAsync();

        Assert.Equal([failed], await IdsAsync($"state=Open&procedureId={procedure}"));
        Assert.Equal([written, failed], await IdsAsync($"state=Open&facilityId={Organization.FacilityId}"));
        Assert.Empty(await IdsAsync($"state=Open&facilityId={Guid.CreateVersion7()}"));
    }

    [Fact]
    public async Task OthersSeeNothing()
    {
        var (_, id) = await CriticalFindingAsync();
        var written = await WrittenAsync();
        var colleague = await SignInAsync("colleague", Role.Technician);
        var requester = await SignInAsync("ask", Role.Requester);
        var stranger = await TestOrganization.CreateAsync(Database);
        var other = new OrganizationClient(await Api.SignInAsync(stranger), stranger);

        Assert.Empty(ItemsOf(await colleague.Client.ReadAsync(Findings)));
        Assert.Equal(HttpStatusCode.NotFound, (await colleague.Client.GetAsync($"{Findings}/{id}")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync(Findings)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await requester.Client.GetAsync($"{Findings}/{id}")).Status);
        Assert.Empty(ItemsOf(await other.ReadAsync(Findings)));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{Findings}/{id}")).Status);

        // Who handed it in sees it. What somebody else wrote down appears with the responsibility.
        Assert.Equal(id, Assert.Single(ItemsOf(await Technician.Client.ReadAsync(Findings))).GetProperty("id").GetGuid());
        await AssignFindingAsync(written, Technician.Member);
        Assert.Equal(2, ItemsOf(await Technician.Client.ReadAsync(Findings)).Count);
    }

    private async Task<IReadOnlyList<Guid>> IdsAsync(string query) =>
        [.. ItemsOf(await Admin.ReadAsync($"{Findings}?{query}")).Select(row => row.GetProperty("id").GetGuid())];
}
