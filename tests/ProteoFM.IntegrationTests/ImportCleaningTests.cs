using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due work of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ImportCleaningTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Locations = "code,name,type,parentCode\n";

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task AnOldPreviewLosesItsRowsAndKeepsItsCounts()
    {
        var admin = await SignInAsync();
        var applied = await admin.ImportAsync("Locations", Locations + "A,One,Building,");
        var ready = await admin.PreviewAsync("Locations", Locations + "B,Two,Building,");
        var blocked = await admin.PreviewAsync("Locations", Locations + "C,,Building,");
        api.Clock.Advance(TimeSpan.FromHours(25));
        admin = await SignInAsync();
        var fresh = await admin.PreviewAsync("Locations", Locations + "D,Four,Building,");

        await Task.WhenAll(SweepAsync(), SweepAsync());

        Assert.Equal((1L, 1L), (await RowsAsync(applied), await RowsAsync(fresh)));
        foreach (var old in (Answer[])[ready, blocked])
        {
            Assert.Equal(0L, await RowsAsync(old));
            var read = await admin.Records.GetAsync($"imports/{old.Id}");
            Assert.Equal("Expired", ImportClient.StatusOf(read));
            Assert.Equal(ImportClient.CountsOf(old), ImportClient.CountsOf(read));
            Assert.Empty(ImportClient.IssuesOf(read));
            (HttpStatusCode, string?) expired = (HttpStatusCode.Conflict, "import.expired");
            Assert.Equal(expired, (await admin.ApplyAsync(read)).Refusal);
            Assert.Equal(expired, (await admin.Records.GetAsync($"imports/{old.Id}/errors")).Refusal);
            Assert.Equal(1L, await organization.ExecuteAsync(
                "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 AND action = 'import.expired' "
                + "AND actor_user_id IS NULL", old.Id));
        }

        Assert.Equal(HttpStatusCode.Created, (await admin.ApplyAsync(fresh)).Status);
        Assert.Equal("Applied", ImportClient.StatusOf(await admin.Records.GetAsync($"imports/{applied.Id}")));
    }

    private async Task<ImportClient> SignInAsync() => new(await api.SignInAsync(organization), organization);

    private async Task<long> RowsAsync(Answer import) => (long)(await organization.ExecuteAsync(
        "SELECT count(*) FROM org.import_rows WHERE batch_id = $1", import.Id))!;

    private async Task SweepAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(api.Clock)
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
