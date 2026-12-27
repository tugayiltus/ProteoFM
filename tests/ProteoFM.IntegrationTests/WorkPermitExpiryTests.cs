using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.IntegrationTests;

/// <summary>What the worker does for permits. Runs alone, because it takes the events and permits of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class WorkPermitExpiryTests(DatabaseFixture database, StorageFixture storage)
    : WorkPermitTestBase(database, storage)
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    /// <summary>The timer counts to the end of the period, not to the moment when the worker saw it.</summary>
    [Fact]
    public async Task TheEndOfThePeriodStopsTheWork()
    {
        var (work, permit, _) = await RunningAsync();
        Api.Clock.Advance(PermitOffice.Period + TimeSpan.FromMinutes(5));

        await Task.WhenAll(SweepAsync(), SweepAsync());

        Assert.Equal("Expired", await Office.StateAsync(permit));
        Assert.Equal("OnHold", await StatusOfAsync(work));
        Assert.Equal(PermitOffice.Period, await Organization.ExecuteAsync(
            "SELECT ended_at - started_at FROM org.time_entries WHERE work_order_id = $1", work));
        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);
        Assert.Equal(["Renew", "HandBack"], (await ActionsAsync(Technician.Client, permit)).OrderDescending());
    }

    [Fact]
    public async Task APermitInItsPeriodGoesOn()
    {
        var (work, permit, _) = await RunningAsync();
        Api.Clock.Advance(PermitOffice.Period - TimeSpan.FromMinutes(1));

        await SweepAsync();

        Assert.Equal("Active", await Office.StateAsync(permit));
        Assert.Equal("InProgress", await StatusOfAsync(work));
    }

    /// <summary>Only people who may decide are asked. The applicant hears of the decision and of the end.</summary>
    [Fact]
    public async Task EveryNoticeReachesItsPerson()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var both = await SignInWithBothAsync("both");
        var work = await GivenWorkAsync();
        var permit = await Office.SubmitAsync(Technician.Client, work, type, [Technician.Member, both.Member]);
        await DeliverAsync();
        Assert.Equal(1, await NoticesAsync(Approver, "WorkPermitSubmitted"));
        Assert.Equal(0, await NoticesAsync(both, "WorkPermitSubmitted"));
        Assert.Equal(0, await NoticesAsync(Technician, "WorkPermitSubmitted"));

        await Office.ApproveAsync(Approver.Client, permit);
        await SuspendAsync(permit);
        await DeliverAsync();

        Assert.Equal(1, await NoticesAsync(Technician, "WorkPermitDecided"));
        Assert.Equal(1, await NoticesAsync(Technician, "WorkPermitEnded"));
    }

    private static async Task<int> NoticesAsync(Person person, string kind) =>
        ItemsOf(await person.Client.ReadAsync("notifications")).Count(row => TextOf(row, "kind") == kind);

    private async Task SweepAsync()
    {
        await using var worker = CreateWorker();
        await worker.GetRequiredService<PermitSweep>().RunAsync(Token);
    }

    private async Task DeliverAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddDueSweep()
        .AddOutboxProcessing()
        .BuildServiceProvider(validateScopes: true);
}
