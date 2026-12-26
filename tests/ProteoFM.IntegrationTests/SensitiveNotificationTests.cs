using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class SensitiveNotificationTests(DatabaseFixture database, MailFixture mail)
    : CatalogTestBase(database), IClassFixture<MailFixture>
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Fact]
    public async Task NobodyOutsideTheTeamIsToldAboutTheWork()
    {
        var member = await SignInAsync("member", Role.Technician);
        var stranger = await SignInAsync("stranger", Role.Technician);
        var closed = await CreateInCategoryAsync(stranger.Member);
        var open = await CreateInCategoryAsync(member.Member);

        // The category closes after the work was given away and before the worker sends the messages.
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(Category, await CreateTeamAsync(member.Member))).Status);
        await DeliverAsync();

        Assert.Empty(ItemsOf(await stranger.Client.ReadAsync("notifications")));
        var told = Assert.Single(ItemsOf(await member.Client.ReadAsync("notifications")));
        Assert.Equal(open, told.GetProperty("workOrderId").GetGuid());
        await mail.WaitAsync(member.Email, 1);
        await mail.WaitAsync(stranger.Email, 0);
        Assert.Equal(NotFound, (await stranger.Client.GetAsync($"work-orders/{closed}")).Refusal);
    }

    private async Task<Guid> CreateInCategoryAsync(Guid assignee)
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            categoryId = Category,
            priority = "Medium",
            title = "Terminal is dark",
            description = "At the first till.",
            assignment = new { assigneeId = assignee },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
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
