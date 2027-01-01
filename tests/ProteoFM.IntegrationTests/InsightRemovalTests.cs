using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Files;

namespace ProteoFM.IntegrationTests;

/// <summary>When a run goes. Runs alone, because the worker looks over every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class InsightRemovalTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : InsightTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    [Fact]
    public async Task ARunGoesAfterHalfAYearAndAnAcceptedNoteStays()
    {
        await AllowAsync();
        var order = OfMeter(await MeasuredAsync());
        var (old, young, note) = (await ExplainAsync(order), await ExplainAsync(order), await ExplainAsync(order));
        await AcceptAsync(note);
        foreach (var id in new[] { old, note })
        {
            await Organization.ExecuteAsync(
                "UPDATE org.analysis_runs SET created_at = created_at - interval '181 days' WHERE id = $1", id);
        }

        await SweepAsync();

        Assert.Equal((0L, 1L, 1L), (await CountOfAsync(old), await CountOfAsync(young), await CountOfAsync(note)));
    }

    private async Task<long> CountOfAsync(Guid id) =>
        (long)(await Organization.ExecuteAsync("SELECT count(*) FROM org.analysis_runs WHERE id = $1", id))!;

    private async Task SweepAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<AnalysisSweep>().RunAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Storage.Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddFileUpkeep()
        .BuildServiceProvider(validateScopes: true);
}
