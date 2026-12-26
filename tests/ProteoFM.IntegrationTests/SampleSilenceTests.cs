using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class SampleSilenceTests(DatabaseFixture database, MailFixture mail)
    : TrialTestBase(database), IClassFixture<MailFixture>
{
    [Fact]
    public async Task ASampleReachesNobodyAndRealWorkStillDoes()
    {
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        var tech = await SignInAsync("tech", Role.Technician);
        await AddSamplesAsync();
        var site = await Organization.ExecuteAsync(
            "SELECT facility_id FROM org.work_orders WHERE tenant_id = $1 LIMIT 1", Organization.Id);
        await Organization.GrantAsync(tech.Member, (Guid)site!, Role.Technician);
        var sample = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_orders WHERE tenant_id = $1 ORDER BY id LIMIT 1", Organization.Id))!;

        await AssignAsync(sample, tech.Member);
        await CommentAsync(Admin, sample, "Look.", tech.Member);
        await DeliverAsync();

        Assert.True(await CountAsync("platform.outbox") > 0);
        Assert.Equal(0, await CountAsync("org.notifications"));
        var real = await CreateWorkAsync(tech.Member);
        await DeliverAsync();
        Assert.Equal(1, await CountAsync("org.notifications"));
        var sent = Assert.Single(await mail.WaitAsync(tech.Email, 1));
        Assert.Contains($"{real}", sent.Text, StringComparison.Ordinal);
    }

    private async Task DeliverAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing()
            .BuildServiceProvider(validateScopes: true);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }
}
