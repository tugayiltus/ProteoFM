using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Files;

namespace ProteoFM.IntegrationTests;

/// <summary>A harmful file of a manual. Runs alone, because the worker looks over every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ManualQuarantineTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : ManualTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    [Fact]
    public async Task AManualStaysWithoutItsHarmfulFileAndTakesAnotherOne()
    {
        var manual = await AddManualAsync();
        Assert.Equal(HttpStatusCode.Created, (await UploadManualAsync(Admin, manual)).Status);
        await Organization.ExecuteAsync(
            "UPDATE org.files SET scan_state = 'Refused', action_due_at = $2 WHERE tenant_id = $1",
            Organization.Id, Api.Clock.GetUtcNow().AddMinutes(-1));

        await using (var worker = CreateWorker())
        {
            while (await worker.GetRequiredService<FileCleanup>().RunAsync(Token) > 0)
            {
            }
        }

        Assert.Equal(0L, await CountAsync("org.files"));
        Assert.Equal(JsonValueKind.Null, (await Admin.ReadAsync($"{Manuals}/{manual}")).GetProperty("file").ValueKind);
        Assert.Equal(HttpStatusCode.Created, (await UploadManualAsync(Admin, manual)).Status);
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
