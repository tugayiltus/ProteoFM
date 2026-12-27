using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class MessageNotificationTests(DatabaseFixture database, MailFixture mail)
    : MessagingTestBase(database), IClassFixture<MailFixture>
{
    private const string Received = "MessageReceived";
    private const string Mentioned = "MessageMentioned";

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Fact]
    public async Task TheTextStandsInNoMailNoEventAndNoLog()
    {
        using var logs = new LogRecorder();
        logs.Listen(Api.Services);
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, id, mentions: [Ben.Member]);

        await DeliverAsync(logs);

        var sent = Assert.Single(await mail.WaitAsync(Ben.Email, 1));
        Assert.Contains($"https://fm.example.test/messages/{id}", sent.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Words, sent.Subject + sent.Text, StringComparison.Ordinal);
        Assert.NotEmpty(logs.Lines);
        Assert.DoesNotContain(logs.Lines, line => line.Contains(Words, StringComparison.Ordinal));
        foreach (var table in new[]
        {
            "platform.outbox", "platform.audit_events", "platform.idempotency_records", "org.notifications",
        })
        {
            Assert.Equal(0L, await Organization.ExecuteAsync(
                $"SELECT count(*) FROM {table} AS kept WHERE tenant_id = $1 AND strpos(kept::text, $2) > 0",
                Organization.Id, Words));
        }

        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.messages AS kept WHERE tenant_id = $1 AND strpos(kept::text, $2) > 0",
            Organization.Id, Words));
    }

    [Fact]
    public async Task ANotificationSaysNothingAboutTheMessageOrTheWork()
    {
        var work = await CreateWorkAsync(Ada.Member);
        var (department, id) = await OpenDepartmentAsync(Ada);
        await WriteAsync(Ada, id, work: work);
        await SetDepartmentAsync(department, Ada, Ben);
        await WriteAsync(Ada, id, work: work);

        await DeliverAsync();

        var answer = await Ben.Client.GetAsync("notifications");
        var row = Assert.Single(ItemsOf(answer.Body));
        Assert.Equal((Received, "Heating"), (TextOf(row, "kind"), TextOf(row, "title")));
        Assert.Equal(id, row.GetProperty("conversationId").GetGuid());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("workOrderId").ValueKind);
        var sent = Assert.Single(await mail.WaitAsync(Ben.Email, 1));
        foreach (var text in new[] { answer.Body.GetRawText(), sent.Subject + sent.Text })
        {
            Assert.DoesNotContain(Words, text, StringComparison.Ordinal);
            Assert.DoesNotContain("Pump", text, StringComparison.Ordinal);
            Assert.DoesNotContain(work.ToString(), text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AMentionInADirectConversationMakesOneNotification()
    {
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, id, mentions: [Ben.Member]);

        await DeliverAsync();

        Assert.Equal([Mentioned], await KindsAsync(Ben));
        Assert.Empty(await KindsAsync(Ada));
        await mail.WaitAsync(Ben.Email, 1);
        Assert.Empty(await mail.ReadAsync(Ada.Email));
    }

    [Fact]
    public async Task ManyUnreadMessagesAreOneNotification()
    {
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, id);
        await WriteAsync(Ada, id);
        await DeliverAsync();
        await WriteAsync(Ada, id);
        await DeliverAsync();
        Assert.Equal([Received], await KindsAsync(Ben));

        // Reading the conversation reads its notification too. After that something new is worth a word again.
        await ReadUpToAsync(Ben, id, 3);
        Assert.Empty(ItemsOf(await Ben.Client.ReadAsync("notifications?unreadOnly=true")));
        await WriteAsync(Ada, id);
        await DeliverAsync();

        Assert.Equal([Received, Received], await KindsAsync(Ben));
        await mail.WaitAsync(Ben.Email, 2);
    }

    [Theory]
    [InlineData("All", new[] { Mentioned, Received, Received })]
    [InlineData("Direct", new[] { Mentioned, Received })]
    [InlineData("Mentions", new[] { Mentioned })]
    [InlineData("Silent", new string[0])]
    public async Task ThePersonChoosesWhichMessagesTheyHearOf(string choice, string[] expected)
    {
        var (_, group) = await OpenDepartmentAsync(Ada, Ben);
        var direct = await OpenAsync(Ada, Ben);
        Assert.Equal(HttpStatusCode.OK, (await Ben.Client.PutAsync("messages/preference", new { messages = choice })).Status);
        Assert.Equal(choice, TextOf(await Ben.Client.ReadAsync("messages/preference"), "messages"));

        await WriteAsync(Ada, direct);
        await WriteAsync(Ada, group);
        await WriteAsync(Ada, group, mentions: [Ben.Member]);
        await DeliverAsync();

        Assert.Equal(expected, await KindsAsync(Ben));
        await mail.WaitAsync(Ben.Email, expected.Length);
        Assert.Equal(2, (await HistoryAsync(Ben, group)).Count);
    }

    [Fact]
    public async Task AMutedConversationIsSilent()
    {
        var (_, group) = await OpenDepartmentAsync(Ada, Ben);
        var direct = await OpenAsync(Ada, Ben);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await Ben.Client.PutAsync($"conversations/{group}/mute", new { isMuted = true })).Status);

        await WriteAsync(Ada, group, mentions: [Ben.Member]);
        await WriteAsync(Ada, direct);
        await DeliverAsync();

        var row = Assert.Single(ItemsOf(await Ben.Client.ReadAsync("notifications")));
        Assert.Equal(direct, row.GetProperty("conversationId").GetGuid());
        var muted = await Ben.Client.ReadAsync($"conversations/{group}");
        Assert.Equal((true, 1), (muted.GetProperty("isMuted").GetBoolean(), muted.GetProperty("unreadCount").GetInt32()));
        Assert.False((await Ada.Client.ReadAsync($"conversations/{group}")).GetProperty("isMuted").GetBoolean());
    }

    [Fact]
    public async Task WithoutMailTheNotificationStaysInTheApp()
    {
        var saved = await Ben.Client.PutAsync("notification-preferences/mail", new
        {
            comments = true,
            mentions = true,
            overdue = true,
            status = true,
            messages = false,
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        var id = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, id);

        // The other choices of the mail stay as they are.
        await CreateWorkAsync(Ben.Member);
        await DeliverAsync();

        Assert.Equal(["Assigned", Received], await KindsAsync(Ben));
        var sent = Assert.Single(await mail.WaitAsync(Ben.Email, 1));
        Assert.Contains("Pump leaks", sent.Text, StringComparison.Ordinal);
        Assert.Equal(Words, TextOf(Assert.Single(await HistoryAsync(Ben, id)), "text"));
    }

    [Fact]
    public async Task WhoHasLeftTheDepartmentHearsNothing()
    {
        var (department, id) = await OpenDepartmentAsync(Ada, Ben);
        await WriteAsync(Ada, id);
        await DeliverAsync();
        await WriteAsync(Ada, id, mentions: [Ben.Member]);
        await SetDepartmentAsync(department, Ada);

        await DeliverAsync();

        // The older one stays without a word about the conversation, and the newer one is never made.
        var row = Assert.Single(ItemsOf(await Ben.Client.ReadAsync("notifications")));
        Assert.All(
            ["conversationId", "title", "actorName"],
            name => Assert.Equal(JsonValueKind.Null, row.GetProperty(name).ValueKind));
        await mail.WaitAsync(Ben.Email, 1);
    }

    private static async Task<IEnumerable<string?>> KindsAsync(Person person) =>
        ItemsOf(await person.Client.ReadAsync("notifications")).Select(row => TextOf(row, "kind"))
            .Order(StringComparer.Ordinal);

    private async Task DeliverAsync(LogRecorder? logs = null)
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
        logs?.Listen(worker);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }
}
