using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>The sweep handles late steps of every organization, so these tests run alone.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ApprovalEscalationTests(DatabaseFixture database) : RoutingTestBase(database)
{
    [Fact]
    public async Task ALateStepIsToldOnceForEachApprover()
    {
        var (approver, next) = (await SignInAsync("first", Role.Planner), await SignInAsync("next", Role.Planner));
        var technician = await SignInAsync("tech", Role.Technician);
        var request = await SendForAsync(Approver(approver.Member, minutes: 60));
        var step = await ApprovalStepAsync(request, 1);

        await SweepAsync();
        var early = await CountTellingsAsync(step, next.Member);
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await SweepAsync();
        await SweepAsync();
        var once = await CountTellingsAsync(step, next.Member);
        var version = await VersionOfRequestAsync(request);
        var passed = await DecideStepAsync(next.Client, request, 1, "pass-on", next.Member);
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await SweepAsync();

        Assert.Equal((0L, 1L, 1), (early, once, version));
        Assert.Equal(HttpStatusCode.OK, passed.Status);
        Assert.Equal(2L, await CountTellingsAsync(step, next.Member));
        Assert.Equal(0L, await CountTellingsAsync(step, technician.Member));
    }

    [Fact]
    public async Task NobodyWithoutTheRightHearsOfALateStep()
    {
        var (member, stranger) = (await SignInAsync("member", Role.Planner), await SignInAsync("stranger", Role.Planner));
        var elsewhere = await SignInAsync("elsewhere", Role.Planner);
        await MoveRightAsync(elsewhere.Member, await Admin.AddFacilityAsync("F-2"));
        var request = await SendForAsync(Approver(member.Member, minutes: 60));
        await MakeSensitiveAsync(Category, await CreateTeamAsync(member.Member));
        var step = await ApprovalStepAsync(request, 1);

        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await SweepAsync();

        Assert.Equal(1L, await CountTellingsAsync(step, member.Member));
        Assert.Equal(0L, await CountTellingsAsync(step, stranger.Member));
        Assert.Equal(0L, await CountTellingsAsync(step, elsewhere.Member));
    }

    [Fact]
    public async Task ADecidedStepIsNeverLate()
    {
        var approver = await SignInAsync("first", Role.Planner);
        var request = await SendForAsync(Approver(approver.Member, minutes: 60));
        await DecideStepAsync(approver.Client, request, 1, "approve");

        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await SweepAsync();

        Assert.Equal(0L, await CountTellingsAsync(await ApprovalStepAsync(request, 1), approver.Member));
    }

    private Task<long> CountTellingsAsync(Guid step, Guid member) => CountEventsAsync("step_late", step, member);

    private async Task SweepAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<DueSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be handled", StringComparison.Ordinal));
    }
}
