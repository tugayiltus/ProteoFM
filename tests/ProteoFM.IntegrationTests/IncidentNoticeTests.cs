using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Security;

namespace ProteoFM.IntegrationTests;

/// <summary>The chain of notices. Runs alone, because the worker takes the events and incidents of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class IncidentNoticeTests(DatabaseFixture database, MailFixture mail)
    : SecurityTestBase(database), IClassFixture<MailFixture>
{
    private const string Reported = "IncidentReported";
    private const string Unanswered = "IncidentUnanswered";

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.security_incidents SET next_notice_at = NULL WHERE next_notice_at IS NOT NULL");
    }

    [Fact]
    public async Task WithoutAnAnswerTheNoticeClimbsLevelByLevel()
    {
        var id = IdOf(await RecordAsync(severity: "Critical"));
        await SweepAsync();
        Assert.Equal((0, 1, 1, 0), await CountsAsync());

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();
        Assert.Equal((0, 1, 2, 0), await CountsAsync());

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await SweepAsync();
        await SweepAsync();
        Assert.Equal((0, 1, 2, 1), await CountsAsync());

        var levels = (await Guard.Client.ReadAsync($"{Incidents}/{id}")).GetProperty("notices").EnumerateArray()
            .Select(notice => (TextOf(notice, "level"), notice.GetProperty("recipients").GetInt32()));
        Assert.Equal([("Guards", 2), ("Supervisors", 1), ("Administrators", 1)], levels);
        Assert.Equal([Reported, Unanswered], (await NoticesAsync(Supervisor.Client)).Select(KindOf).Order());
    }

    [Fact]
    public async Task TheFirstAnswerEndsTheChain()
    {
        var id = IdOf(await RecordAsync(severity: "Critical"));
        await RespondAsync(Relief, id);

        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        await SweepAsync();

        Assert.Equal((0, 1, 1, 0), await CountsAsync());
    }

    /// <summary>Neither the notification nor the message says what happened or where, or who recorded it.</summary>
    [Fact]
    public async Task ANoticeNamesNoContent()
    {
        var id = IdOf(await RecordAsync());
        await SweepAsync();

        var told = Assert.Single(await NoticesAsync(Relief.Client));
        Assert.Equal(id, told.GetProperty("incidentId").GetGuid());
        var sent = Assert.Single(await mail.WaitAsync(Relief.Email, 1));
        foreach (var text in new[] { told.ToString(), sent.Subject, sent.Text })
        {
            Assert.DoesNotContain("Quexal", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Zorvane", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("guard@", text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains($"https://fm.example.test/security/incidents/{id}", sent.Text, StringComparison.Ordinal);
    }

    /// <summary>The person lost the role between the record and the message, and after the message.</summary>
    [Fact]
    public async Task WhoLostTheRightIsNotToldAndNotLedThere()
    {
        await RecordAsync();
        await EndRoleAsync(Supervisor);
        await SweepAsync();
        Assert.Empty(await NoticesAsync(Supervisor.Client));

        await EndRoleAsync(Relief);

        Assert.DoesNotContain(
            await NoticesAsync(Relief.Client), notice => notice.GetProperty("incidentId").ValueKind == JsonValueKind.String);
    }

    [Fact]
    public async Task TheHolderHearsThatTheReviewSentItBack()
    {
        var id = IdOf(await RecordAsync());
        await ResolveAsync(Guard, id);
        await ReviewAsync(Supervisor, id, isAccepted: false, "The door is still open.");

        await SweepAsync();

        Assert.Equal("IncidentReturned", KindOf(Assert.Single(await NoticesAsync(Guard.Client))));
    }

    /// <summary>Without another guard the first notice goes to the administrators, so somebody hears about it.</summary>
    [Fact]
    public async Task ALevelWithoutAnybodyTellsTheAdministrators()
    {
        await EndRoleAsync(Relief);
        await EndRoleAsync(Supervisor);
        await RecordAsync(severity: "Low");

        await SweepAsync();

        Assert.Equal(Reported, KindOf(Assert.Single(await NoticesAsync(Admin))));
    }

    /// <summary>An own role opens the incidents like the role of the guard, so its holder hears of them like a guard.</summary>
    [Fact]
    public async Task AnOwnRoleForIncidentsIsToldAtItsLevel()
    {
        var desk = await SignInAsync("desk", Role.Requester);
        await GiveOwnRoleAsync(desk, "Desk", "HandleIncidents", "ManageWorkOrders");
        await RecordAsync(severity: "Critical");
        await SweepAsync();
        Assert.Equal([Reported], (await NoticesAsync(desk.Client)).Select(KindOf));
        Assert.Empty(await NoticesAsync(Admin));

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await SweepAsync();

        Assert.Equal([Reported, Unanswered], (await NoticesAsync(desk.Client)).Select(KindOf).Order());
        Assert.Empty(await NoticesAsync(Admin));
    }

    private static string? KindOf(JsonElement notice) => TextOf(notice, "kind");

    private static async Task<IReadOnlyList<JsonElement>> NoticesAsync(OrganizationClient person) =>
        ItemsOf(await person.ReadAsync("notifications"));

    private async Task<(int Guard, int Relief, int Supervisor, int Admin)> CountsAsync() => (
        (await NoticesAsync(Guard.Client)).Count, (await NoticesAsync(Relief.Client)).Count,
        (await NoticesAsync(Supervisor.Client)).Count, (await NoticesAsync(Admin)).Count);

    /// <summary>The person stays a member, so that the notifications can still be read.</summary>
    private async Task EndRoleAsync(Person person)
    {
        await Organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", person.Member);
        await Organization.GrantAsync(person.Member, Organization.FacilityId, Role.Technician);
    }

    private async Task SweepAsync()
    {
        await using var worker = CreateWorker(mail.Settings);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<IncidentNoticeSweep>().RunAsync(Token);
        await DeliverAsync(worker);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be sent", StringComparison.Ordinal));
    }
}
