using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Who hears about a correction that is owed, and when. Runs alone, because the worker takes the events and findings of
/// every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class FindingReminderTests(DatabaseFixture database, MailFixture mail)
    : FindingTestBase(database), IClassFixture<MailFixture>
{
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync("UPDATE org.findings SET next_notice_at = NULL WHERE next_notice_at IS NOT NULL");
    }

    [Fact]
    public async Task TheResponsiblePersonAndASuperiorHearOfIt()
    {
        var superior = await SignInAsync("superior", Role.FacilityAdmin);
        await EscalateAtAsync(200, "FacilityAdmin");
        var id = await WrittenAsync();
        await AssignFindingAsync(id, Technician.Member);
        await DeliverAsync();
        Assert.Equal(["FindingAssigned"], await KindsAsync(Technician));

        await PassAsync(TimeSpan.FromHours(49));
        await SweepAsync();
        await DeliverAsync();
        Assert.Equal(["FindingAssigned", "FindingDue"], await KindsAsync(Technician));
        Assert.Empty(await KindsAsync(Planner));

        await PassAsync(TimeSpan.FromHours(24));
        await SweepAsync();
        await DeliverAsync();
        Assert.Equal(["FindingAssigned", "FindingDue", "FindingOverdue"], await KindsAsync(Technician));
        Assert.Equal(["FindingOverdue"], await KindsAsync(Planner));
        Assert.Empty(await KindsAsync(superior));

        await PassAsync(TimeSpan.FromDays(3));
        await SweepAsync();
        await DeliverAsync();
        Assert.Equal(["FindingEscalated"], await KindsAsync(superior));
        var told = Assert.Single(await ListAsync(superior));
        Assert.Equal(id, told.GetProperty("findingId").GetGuid());
        Assert.Equal("The door sticks.", TextOf(told, "title"));
        var sent = Assert.Single(await mail.WaitAsync(superior.Email, 1));
        Assert.Contains("The door sticks.", sent.Text, StringComparison.Ordinal);
        Assert.Contains($"https://fm.example.test/findings/{id}", sent.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NobodyOutsideTheTeamsHearsOfAFindingOfSensitiveWork()
    {
        const string Title = "The safe stands open.";
        var handler = await SignInAsync("handler", Role.Planner);
        var outsider = await SignInAsync("outsider", Role.Technician);
        var superior = await SignInAsync("superior", Role.FacilityAdmin);
        await EscalateAtAsync(200, "FacilityAdmin");
        var id = await WriteAtWorkAsync(handler.Client, await SensitiveWorkAsync(handler), Title);
        Done(await TryAssignFindingAsync(handler.Client, id, outsider.Member));

        await DeliverAsync();
        foreach (var hours in new[] { 49, 24, 72 })
        {
            await PassAsync(TimeSpan.FromHours(hours));
            await SweepAsync();
            await DeliverAsync();
        }

        // The responsible person still hears of it, because the correction is theirs.
        Assert.Equal(["FindingAssigned", "FindingDue", "FindingOverdue"], await KindsAsync(outsider));
        Assert.Contains("FindingOverdue", await KindsAsync(handler));

        // The level names somebody who may not see the finding. The planner inside the teams hears of it instead.
        Assert.Contains("FindingEscalated", await KindsAsync(handler));
        Assert.DoesNotContain("FindingOverdue", await KindsAsync(Planner));
        Assert.DoesNotContain("FindingEscalated", await KindsAsync(superior));
        Assert.DoesNotContain(
            Title, (await Admin.ReadAsync("notifications")).GetRawText(), StringComparison.Ordinal);
        await mail.WaitAsync(Planner.Email, 0);
        await mail.WaitAsync(superior.Email, 0);
    }

    /// <summary>Nobody who plans may see the finding any more, so the responsible person hears of each level.</summary>
    [Fact]
    public async Task TheResponsiblePersonHearsOfItWhenNoPlannerMaySeeIt()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var superior = await SignInAsync("superior", Role.FacilityAdmin);
        await EscalateAtAsync(200, "FacilityAdmin");
        var id = await WriteAtWorkAsync(handler.Client, await SensitiveWorkAsync(handler), "The safe stands open.");
        Done(await TryAssignFindingAsync(handler.Client, id, Technician.Member));
        await SetTeamAsync(
            (Guid)(await Organization.ExecuteAsync(
                "SELECT team_id FROM org.team_members WHERE membership_id = $1", handler.Member))!, Technician.Member);

        await PassAsync(TimeSpan.FromDays(7));
        for (var sweep = 0; sweep < 3; sweep++)
        {
            await SweepAsync();
        }

        await DeliverAsync();
        Assert.Contains("FindingEscalated", await KindsAsync(Technician));
        foreach (var person in new[] { handler, superior, Planner })
        {
            Assert.DoesNotContain("FindingOverdue", await KindsAsync(person));
            Assert.DoesNotContain("FindingEscalated", await KindsAsync(person));
        }
    }

    [Fact]
    public async Task TheSameReminderGoesOnce()
    {
        var id = await WrittenAsync();
        await AssignFindingAsync(id, Technician.Member);
        await DeliverAsync();
        await PassAsync(TimeSpan.FromHours(49));

        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();
        await DeliverAsync();

        // A failed verification brings the correction back. The reminders before it do not come again.
        await CorrectAsync(Technician.Client, id);
        await VerifyAsync(Planner.Client, id, passed: false);
        await SweepAsync();
        await DeliverAsync();

        Assert.Equal(["FindingAssigned", "FindingDue", "FindingReopened"], await KindsAsync(Technician));
    }

    [Fact]
    public async Task AWaitingReminderOfAClosedFindingIsDropped()
    {
        var id = await WrittenAsync();
        await AssignFindingAsync(id, Technician.Member);
        await DeliverAsync();
        await PassAsync(TimeSpan.FromHours(49));
        await SweepAsync();

        await CorrectAsync(Technician.Client, id);
        await VerifyAsync(Planner.Client, id);
        await DeliverAsync();
        await PassAsync(TimeSpan.FromDays(3));

        Assert.Equal(0, await SweepAsync());
        await DeliverAsync();
        Assert.Equal(["FindingAssigned"], await KindsAsync(Technician));
        Assert.Empty(await KindsAsync(Planner));
    }

    [Fact]
    public async Task ANewDueTimeStartsTheRemindersAgain()
    {
        var id = await WrittenAsync();
        await AssignFindingAsync(id, Technician.Member);
        await PassAsync(TimeSpan.FromHours(49));
        await SweepAsync();
        await AssignFindingAsync(id, Technician.Member, InThreeDays);
        Assert.Equal(0, await SweepAsync());
        await PassAsync(TimeSpan.FromHours(49));
        await SweepAsync();
        await DeliverAsync();

        Assert.Equal(
            ["FindingAssigned", "FindingAssigned", "FindingDue", "FindingDue"],
            (await KindsAsync(Technician)).Order(StringComparer.Ordinal));
    }

    /// <summary>The finding is hidden with its work, so somebody who may see both hears of it.</summary>
    [Fact]
    public async Task APlannerWithALimitDoesNotKeepTheFindingFromTheOthers()
    {
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        var limited = await SignInAsync("limited", Role.FacilityAdmin);
        await Organization.ExecuteAsync(
            "INSERT INTO org.work_type_grants (tenant_id, membership_id, work_type_id, created_at) "
            + "SELECT tenant_id, unnest($1::uuid[]), id, now() FROM org.work_types "
            + "WHERE tenant_id = $2 AND key = 'calibration'",
            new[] { Planner.Member, limited.Member }, Organization.Id);
        await EscalateAtAsync(200, "FacilityAdmin");
        var created = await Admin.PostAsync(
            Findings, new { title = "The seal leaks.", severity = "Medium", workOrderId = await CreateWorkAsync() });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        await AssignFindingAsync(created.Id, Technician.Member);

        // Each sweep takes one notice, and the first one is the reminder that is too late.
        await PassAsync(TimeSpan.FromDays(4));
        await SweepAsync();
        await SweepAsync();
        await DeliverAsync();
        Assert.Equal(["FindingOverdue"], await KindsAsync(manager));

        await PassAsync(TimeSpan.FromDays(3));
        await SweepAsync();
        await DeliverAsync();
        Assert.Equal(["FindingOverdue", "FindingEscalated"], await KindsAsync(manager));
        Assert.Empty(await KindsAsync(Planner));
        Assert.Empty(await KindsAsync(limited));
    }

    [Fact]
    public async Task AReminderThatIsTooLateIsLeftOut()
    {
        var id = await WrittenAsync();
        await AssignFindingAsync(id, Technician.Member);
        await DeliverAsync();
        await PassAsync(TimeSpan.FromDays(4));

        await SweepAsync();
        await SweepAsync();
        await DeliverAsync();

        Assert.Equal(["FindingAssigned", "FindingOverdue"], await KindsAsync(Technician));
    }

    [Fact]
    public async Task WhoeverWantsNoRemindersGetsNone()
    {
        var saved = await Technician.Client.PutAsync(
            "notification-preferences",
            new { comments = true, mentions = true, overdue = false, status = true, email = false });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        var id = await WrittenAsync();
        await AssignFindingAsync(id, Technician.Member);
        await PassAsync(TimeSpan.FromHours(49));

        await SweepAsync();
        await DeliverAsync();

        Assert.Equal(["FindingAssigned"], await KindsAsync(Technician));
    }

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(Person person) =>
        ItemsOf(await person.Client.ReadAsync("notifications"));

    /// <summary>What a person was told, the first one first.</summary>
    private static async Task<IReadOnlyList<string?>> KindsAsync(Person person) =>
        [.. (await ListAsync(person)).Reverse().Select(row => TextOf(row, "kind"))];

    private async Task EscalateAtAsync(int percent, string recipient)
    {
        var rules = await Admin.PostAsync("escalation-rule-sets", new
        {
            facilityId = (Guid?)null,
            levels = new[] { new { percent, recipients = new[] { recipient } } },
        });
        Assert.Equal(HttpStatusCode.Created, rules.Status);
    }

    private async Task<int> SweepAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        var count = await worker.GetRequiredService<FindingSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be sent", StringComparison.Ordinal));
        return count;
    }

    private async Task DeliverAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddOutboxProcessing()
        .AddDueSweep()
        .BuildServiceProvider(validateScopes: true);
}
