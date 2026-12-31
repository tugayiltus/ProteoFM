using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Planned reports: one delivery for each recipient and period, and an answer of the recipient's own rights. Runs alone, because
/// the worker takes the schedules and the events of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class ReportScheduleTests(DatabaseFixture database, MailFixture mail)
    : ReportTestBase(database), IClassFixture<MailFixture>
{
    private const string Schedules = "report-schedules";
    private const string Runs = "report-runs";
    private const string Reader = "near";
    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string?) Expired = (HttpStatusCode.Conflict, "report_run.expired");
    private static readonly (HttpStatusCode, string?) Finished = (HttpStatusCode.Conflict, "report_run.finished");

    private static readonly (HttpStatusCode, string?) WithoutRight =
        (HttpStatusCode.UnprocessableEntity, "report_schedule.recipient_without_right");

    private Guid admin;
    private Guid member;
    private OrganizationClient reader = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.report_schedules SET state = 'Stopped', next_run_at = NULL WHERE next_run_at IS NOT NULL");
        await Organization.ExecuteAsync("UPDATE org.report_runs SET next_try_at = NULL WHERE next_try_at IS NOT NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE id = $1", Organization.FacilityId);
        reader = await AddPersonAsync(Reader, Role.Planner);
        admin = await Admin.MemberAsync(Organization.AdminEmail);
        member = await Admin.MemberAsync(EmailOf(Reader));
    }

    [Fact]
    public async Task TwoRecipientsWithDifferentRightsGetDifferentRows()
    {
        var far = await AddSiteAsync("FAR", "UTC");
        await AddWorkAsync(Organization.FacilityId, "Near one");
        await AddWorkAsync(far, "Far one");
        var schedule = await CreateAsync(PlanOf([admin, member]));

        await RunAsync(schedule);

        var (own, theirs) = (await RunOfAsync(Admin, admin), await RunOfAsync(reader, member));
        var (all, near) = (await DownloadAsync(Admin, own), await DownloadAsync(reader, theirs));
        Assert.Contains("Far one", all, StringComparison.Ordinal);
        Assert.Contains("Near one", all, StringComparison.Ordinal);
        Assert.Contains("Near one", near, StringComparison.Ordinal);
        Assert.DoesNotContain("Far", near, StringComparison.Ordinal);
        // The link of somebody else opens nothing, also for the person who planned it.
        Assert.Equal(NotFound, Of(await Admin.GetAsync(FileOf(theirs))));
        Assert.Equal(NotFound, Of(await reader.GetAsync(FileOf(own))));
    }

    [Fact]
    public async Task OnePeriodGivesOneDeliveryToEachRecipient()
    {
        var schedule = await CreateAsync(PlanOf([member]));
        await RunAsync(schedule);

        await StartDueAsync();
        await DeliverAsync();
        // The same run again, as after a worker that stopped in the middle.
        await Organization.ExecuteAsync(
            "UPDATE org.report_schedules SET next_run_at = next_run_at - interval '1 day' WHERE id = $1", schedule.Id);
        await StartDueAsync();
        await DeliverAsync();

        Assert.Single(await RunsAsync(Admin));
        var run = Assert.Single(await RunsAsync(reader));
        Assert.Equal("Sent", TextOf(run, "state"));
        Assert.Single(await LinksAsync(run));
    }

    [Fact]
    public async Task AChangeOfTheClockGivesOneDeliveryForThePeriod()
    {
        const int HalfPastTwo = 150;
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'Europe/Berlin' WHERE id = $1", Organization.FacilityId);
        var change = NextAutumnChange();
        await GoToAsync(At(change.AddDays(-1)).AddHours(12));
        await CreateAsync(PlanOf([member], minute: HalfPastTwo));

        // The clock shows half past two at 00:30 and again at 01:30 of UTC.
        await GoToAsync(At(change).AddMinutes(30));
        await StartDueAsync();
        await GoToAsync(At(change).AddMinutes(90));
        await StartDueAsync();

        var run = Assert.Single(await RunsAsync(Admin));
        Assert.Equal(Text(change.AddDays(-1)), TextOf(run, "periodFrom"));
        await GoToAsync(At(change.AddDays(1)).AddMinutes(90));
        await StartDueAsync();
        Assert.Equal(2, (await RunsAsync(Admin)).Count);
    }

    [Fact]
    public async Task TheRightOfARecipientIsCheckedAgainAtTheSending()
    {
        var schedule = await CreateAsync(PlanOf([admin, member]));
        await GoToAsync(NextRunOf(schedule));
        await StartDueAsync();
        await ChangeRoleAsync(Reader, Role.Requester);

        await DeliverAsync();

        var refused = await RunOfAsync(Admin, member);
        Assert.Equal("Refused", TextOf(refused, "state"));
        Assert.Equal("Sent", TextOf(await RunOfAsync(Admin, admin), "state"));
        Assert.Empty(await LinksAsync(refused));

        await ChangeRoleAsync(Reader, Role.Planner);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(refused, "retry")).Status);
        await DeliverAsync();
        Assert.Equal("Sent", TextOf(await RunOfAsync(Admin, member), "state"));
    }

    [Fact]
    public async Task ARecipientWhoLostTheRightCannotUseTheOldLink()
    {
        await RunAsync(await CreateAsync(PlanOf([member])));
        var run = await RunOfAsync(reader, member);
        await DownloadAsync(reader, run);

        await ChangeRoleAsync(Reader, Role.Requester);

        Assert.Equal(Forbidden, Of(await reader.GetAsync(FileOf(run))));
    }

    [Fact]
    public async Task ALinkEndsAfterItsTimeAndWhenTheOwnerCancelsIt()
    {
        await RunAsync(await CreateAsync(PlanOf([admin, member])));
        var (own, theirs) = (await RunOfAsync(Admin, admin), await RunOfAsync(reader, member));
        Assert.True(theirs.GetProperty("canDownload").GetBoolean());

        Assert.Equal(NotFound, Of(await reader.PostAsync($"{Runs}/{IdOf(theirs)}/cancel", new { version = VersionOf(theirs) })));
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(await RunOfAsync(Admin, member), "cancel")).Status);
        Assert.Equal(Expired, Of(await reader.GetAsync(FileOf(theirs))));
        Assert.Equal(Finished, Of(await StepAsync(await RunOfAsync(Admin, member), "retry")));

        await DownloadAsync(Admin, own);
        await GoToAsync(own.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Equal(Expired, Of(await Admin.GetAsync(FileOf(own))));
        Assert.False((await RunOfAsync(Admin, admin)).GetProperty("canDownload").GetBoolean());
    }

    [Fact]
    public async Task AFailedDeliveryStandsInTheHistoryAndIsTriedAgain()
    {
        var schedule = await CreateAsync(PlanOf([member]));
        await GoToAsync(NextRunOf(schedule));
        await StartDueAsync();
        await DeliverAsync(hasMail: false);

        var failed = Assert.Single(await RunsAsync(Admin));
        Assert.Equal(("Failed", 1), (TextOf(failed, "state"), failed.GetProperty("attempts").GetInt32()));
        Assert.False(string.IsNullOrEmpty(TextOf(failed, "lastError")));
        Assert.Equal(JsonValueKind.Null, Assert.Single(await RunsAsync(reader)).GetProperty("lastError").ValueKind);
        Assert.Equal(Expired, Of(await reader.GetAsync(FileOf(failed))));

        await GoToAsync(failed.GetProperty("nextTryAt").GetDateTimeOffset());
        await StartDueAsync();
        await DeliverAsync(hasMail: false);
        var again = Assert.Single(await RunsAsync(Admin));
        Assert.Equal(("Failed", 2), (TextOf(again, "state"), again.GetProperty("attempts").GetInt32()));

        Assert.Equal(HttpStatusCode.OK, (await StepAsync(again, "retry")).Status);
        await DeliverAsync();
        var sent = Assert.Single(await RunsAsync(Admin));
        Assert.Equal("Sent", TextOf(sent, "state"));
        Assert.Equal(JsonValueKind.Null, sent.GetProperty("lastError").ValueKind);
        Assert.Single(await LinksAsync(sent));
        Assert.Equal(Finished, Of(await StepAsync(sent, "retry")));
    }

    [Fact]
    public async Task AScheduleThatCannotStartDoesNotStopTheOthers()
    {
        var broken = await CreateAsync(PlanOf([member], name: "Broken"));
        var sound = await CreateAsync(PlanOf([member], name: "Sound"));
        await Organization.ExecuteAsync(
            "UPDATE org.report_schedules SET report_id = 'R99', next_run_at = next_run_at - interval '1 minute' WHERE id = $1",
            broken.Id);
        await GoToAsync(NextRunOf(sound));

        await StartDueAsync();

        Assert.Equal("Sound", TextOf(Assert.Single(await RunsAsync(Admin)), "name"));
        await Organization.ExecuteAsync(
            "UPDATE org.report_schedules SET state = 'Stopped', next_run_at = NULL WHERE id = $1", broken.Id);
    }

    [Fact]
    public async Task AScheduleEndsWithItsLastDayAndWithTheRightOfItsOwner()
    {
        var first = await CreateAsync(PlanOf([member], name: "Short", lastDay: 1));
        await RunAsync(first);
        Assert.Equal("Ended", TextOf(await Admin.ReadAsync($"{Schedules}/{first.Id}"), "state"));

        var second = await Admin.PostAsync(Schedules, PlanOf([member], name: "Planned by the reader"));
        await Organization.ExecuteAsync(
            """
            UPDATE org.report_schedules SET user_id =
                (SELECT user_id FROM identity.memberships WHERE tenant_id = $3 AND id = $2) WHERE id = $1
            """,
            second.Id, member, Organization.Id);
        await ChangeRoleAsync(Reader, Role.Requester);
        await GoToAsync(NextRunOf(second));
        await StartDueAsync();
        await ChangeRoleAsync(Reader, Role.Planner);

        var ended = await reader.ReadAsync($"{Schedules}/{second.Id}");
        Assert.Equal("OwnerWithoutRight", TextOf(ended, "state"));
        Assert.Equal(JsonValueKind.Null, ended.GetProperty("nextRunAt").ValueKind);
        Assert.Single(await RunsAsync(reader));
    }

    [Fact]
    public async Task ARecipientWithoutTheRightLooksLikeOneWhoDoesNotExist()
    {
        await AddPersonAsync("author", Role.Requester);
        var stranger = await Admin.MemberAsync(EmailOf("author"));
        var far = await AddSiteAsync("FAR", "UTC");

        Assert.Equal(WithoutRight, Of(await Admin.PostAsync(Schedules, PlanOf([stranger]))));
        Assert.Equal(WithoutRight, Of(await Admin.PostAsync(Schedules, PlanOf([Guid.NewGuid()]))));
        // The reader does not see the other site, so nothing about it can go there.
        Assert.Equal(WithoutRight, Of(await Admin.PostAsync(Schedules, PlanOf([member], filter: new { facilityId = far }))));
        Assert.Equal(Forbidden, Of(await reader.PostAsync(Schedules, PlanOf([member], filter: new { facilityId = far }))));

        var options = (await Admin.ReadAsync($"{Schedules}/recipients?reportId=R01")).EnumerateArray();
        Assert.Equal(new[] { admin, member }.Order(), options.Select(IdOf).Order());
        var distant = (await Admin.ReadAsync($"{Schedules}/recipients?reportId=R01&facilityId={far}")).EnumerateArray();
        Assert.Equal([admin], distant.Select(IdOf));
    }

    [Fact]
    public async Task AScheduleThatMakesNoSenseIsRefused()
    {
        await AssertRefusedAsync("name", PlanOf([member], name: " "));
        await AssertRefusedAsync("reportId", PlanOf([member], report: "R99"));
        await AssertRefusedAsync("day", PlanOf([member], frequency: "Weekly"));
        await AssertRefusedAsync("day", PlanOf([member], frequency: "Monthly", day: 29));
        await AssertRefusedAsync("day", PlanOf([member], day: 1));
        await AssertRefusedAsync("minute", PlanOf([member], minute: 1440));
        await AssertRefusedAsync("recipientIds", PlanOf([]));
        await AssertRefusedAsync("recipientIds", PlanOf([member, member]));
        await AssertRefusedAsync("filter", PlanOf([member], filter: new { from = "2027-01-01" }));
        await AssertRefusedAsync("language", PlanOf([member], language: "it"));
        await AssertRefusedAsync("language", PlanOf([member], language: string.Empty));
        await AssertRefusedAsync("validUntil", PlanOf([member], lastDay: 0));
        await AssertRefusedAsync("validUntil", PlanOf([member], lastDay: 400));
    }

    /// <summary>The language of the plan holds for the message and the file, whatever is open in the app of the recipient.</summary>
    [Fact]
    public async Task APlanKeepsTheLanguageOfItsMessageAndFile()
    {
        var schedule = await CreateAsync(PlanOf([member], language: "de"));
        Assert.Equal("de", TextOf(schedule.Body, "language"));

        await RunAsync(schedule);

        var run = await RunOfAsync(reader, member);
        Assert.Equal(["Bericht Eröffnete Arbeit"], await SubjectsAsync(run));
        Assert.Contains("Standort", await DownloadAsync(reader, run), StringComparison.Ordinal);

        // A change counts for the next run. The one before keeps its language.
        var version = VersionOf(await Admin.ReadAsync($"{Schedules}/{schedule.Id}"));
        var changed = await Admin.PutAsync($"{Schedules}/{schedule.Id}", new { version, plan = PlanOf([member], language: "es") });
        Assert.Equal("es", TextOf(changed.Body, "language"));
        Assert.Contains("Standort", await DownloadAsync(reader, run), StringComparison.Ordinal);
    }

    /// <summary>Without a language the message has the one of the recipient, and the file the one that is open in the app.</summary>
    [Fact]
    public async Task APlanWithoutALanguageFollowsTheRecipient()
    {
        await Organization.ExecuteAsync(
            "UPDATE identity.users SET locale = 'es' WHERE id = (SELECT user_id FROM identity.memberships WHERE id = $1)", member);
        var schedule = await CreateAsync(PlanOf([member]));
        Assert.Null(TextOf(schedule.Body, "language"));

        await RunAsync(schedule);

        var run = await RunOfAsync(reader, member);
        Assert.StartsWith("Informe ", Assert.Single(await SubjectsAsync(run)), StringComparison.Ordinal);
        Assert.Contains("Site", await DownloadAsync(reader, run), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyTheOwnerSeesAndStopsASchedule()
    {
        var schedule = await CreateAsync(PlanOf([member]));
        var stop = $"{Schedules}/{schedule.Id}/stop";
        await GoToAsync(NextRunOf(schedule));
        await StartDueAsync();

        Assert.Empty(ItemsOf(await reader.ReadAsync(Schedules)));
        Assert.Equal(NotFound, Of(await reader.GetAsync($"{Schedules}/{schedule.Id}")));
        Assert.Equal(NotFound, Of(await reader.PostAsync(stop, new { version = schedule.Version })));
        Assert.Equal("version.conflict", (await Admin.PostAsync(stop, new { version = 0 })).Refusal.Code);

        var current = VersionOf(await Admin.ReadAsync($"{Schedules}/{schedule.Id}"));
        var stopped = await Admin.PostAsync(stop, new { version = current });
        await DeliverAsync();

        Assert.Equal(HttpStatusCode.OK, stopped.Status);
        Assert.Equal("Stopped", TextOf(stopped.Body, "state"));
        // The message was on its way and is not sent any more.
        var run = Assert.Single(await RunsAsync(Admin));
        Assert.Equal("Cancelled", TextOf(run, "state"));
        Assert.Empty(await LinksAsync(run));

        var plan = PlanOf([member], name: "Again");
        var changed = await Admin.PutAsync($"{Schedules}/{schedule.Id}", new { version = stopped.Version, plan });
        Assert.Equal(("Active", "Again"), (TextOf(changed.Body, "state"), TextOf(changed.Body, "name")));
    }

    [Fact]
    public async Task NoAnswerNamesTheTeamOfTheFilter()
    {
        const string TeamName = "Nightingale";
        var far = await AddSiteAsync("FAR", "UTC");
        var team = (await Admin.PostAsync("teams", new { facilityId = far, name = TeamName })).Id;
        var schedule = await CreateAsync(PlanOf([member], filter: new { teamId = team }));

        await RunAsync(schedule);

        var run = await RunOfAsync(reader, member);
        Assert.DoesNotContain(TeamName, await DownloadAsync(reader, run), StringComparison.Ordinal);
        Assert.DoesNotContain(TeamName, run.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(team.ToString(), run.GetRawText(), StringComparison.Ordinal);
        Assert.All(await LinksAsync(run), text => Assert.DoesNotContain(TeamName, text, StringComparison.Ordinal));
    }

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    private static int VersionOf(JsonElement row) => row.GetProperty("version").GetInt32();

    private static string FileOf(JsonElement run) => $"{Runs}/{IdOf(run)}/file?language=en";

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTimeOffset At(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private static DateTimeOffset NextRunOf(Answer schedule) => schedule.Body.GetProperty("nextRunAt").GetDateTimeOffset();

    private static async Task<string> DownloadAsync(OrganizationClient person, JsonElement run) =>
        Encoding.UTF8.GetString(await person.ReadBytesAsync(FileOf(run)));

    private static async Task<IReadOnlyList<JsonElement>> RunsAsync(OrganizationClient person) =>
        ItemsOf(await person.ReadAsync(Runs));

    /// <summary>The last Sunday of an October at least two days ahead.</summary>
    private DateOnly NextAutumnChange()
    {
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var last = LastSunday(today.Year);
        return last > today.AddDays(2) ? last : LastSunday(today.Year + 1);

        static DateOnly LastSunday(int year)
        {
            var end = new DateOnly(year, 10, 31);
            return end.AddDays(-(int)end.DayOfWeek);
        }
    }

    /// <summary>Every midnight a report about the day before, as values.</summary>
    /// <param name="lastDay">How many days from today it is valid.</param>
    private object PlanOf(
        Guid[] recipients, string name = "Work", string report = "R01", string frequency = "Daily", int? day = null,
        int minute = 0, int lastDay = 30, object? filter = null, string? language = null) => new
        {
            name,
            reportId = report,
            facilityId = Organization.FacilityId,
            filter = filter ?? new { },
            format = "Csv",
            frequency,
            day,
            minute,
            recipientIds = recipients,
            validUntil = Text(DateOnly.FromDateTime(Now.UtcDateTime).AddDays(lastDay)),
            language,
        };

    private async Task<Answer> CreateAsync(object plan)
    {
        var created = await Admin.PostAsync(Schedules, plan);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created;
    }

    private async Task AssertRefusedAsync(string field, object plan)
    {
        var refused = await Admin.PostAsync(Schedules, plan);
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal([field], refused.Fields);
    }

    private async Task<JsonElement> RunOfAsync(OrganizationClient person, Guid membership)
    {
        var name = membership == admin ? await NameAsync(Organization.AdminEmail) : await NameAsync(EmailOf(Reader));
        return Assert.Single(await RunsAsync(person), run => TextOf(run, "recipientName") == name);
    }

    private async Task<string?> NameAsync(string email) => (string?)await Organization.ExecuteAsync(
        "SELECT display_name FROM identity.users WHERE email = $1", email);

    private Task<Answer> StepAsync(JsonElement run, string step) =>
        Admin.PostAsync($"{Runs}/{IdOf(run)}/{step}", new { version = VersionOf(run) });

    private static IReadOnlyList<JsonElement> ItemsOf(JsonElement page) => [.. page.GetProperty("items").EnumerateArray()];

    private static string? TextOf(JsonElement row, string name) => row.GetProperty(name).GetString();

    private string EmailOf(string name) => $"{name}@{Organization.Slug}.test";

    /// <summary>The texts of the messages with the link to this run.</summary>
    private async Task<IReadOnlyList<string>> LinksAsync(JsonElement run) =>
        [.. (await MessagesAsync(run)).Select(message => message.Text)];

    private async Task<IReadOnlyList<string>> SubjectsAsync(JsonElement run) =>
        [.. (await MessagesAsync(run)).Select(message => message.Subject)];

    private async Task<List<Mail>> MessagesAsync(JsonElement run)
    {
        var received = new List<Mail>();
        foreach (var email in new[] { Organization.AdminEmail, EmailOf(Reader) })
        {
            received.AddRange(await mail.ReadAsync(email));
        }

        return received.FindAll(
            message => message.Text.Contains($"https://fm.example.test/reports/runs/{IdOf(run)}", StringComparison.Ordinal));
    }

    /// <summary>Sessions do not last that long, so the people sign in again.</summary>
    private async Task GoToAsync(DateTimeOffset time)
    {
        Api.Clock.Advance(time - Now);
        Admin = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        reader = new OrganizationClient(await Api.SignInAsync(Organization, EmailOf(Reader)), Organization);
    }

    /// <summary>Goes to the next run, starts it and delivers its messages.</summary>
    private async Task RunAsync(Answer schedule)
    {
        await GoToAsync(NextRunOf(schedule));
        await StartDueAsync();
        await DeliverAsync();
    }

    private async Task StartDueAsync()
    {
        await using var worker = CreateWorker(hasMail: true);
        await worker.GetRequiredService<ReportSweep>().RunAsync(Token);
    }

    /// <param name="hasMail">False for a worker that knows no mail server.</param>
    private async Task DeliverAsync(bool hasMail = true)
    {
        await using var worker = CreateWorker(hasMail);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker(bool hasMail) => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings)
            .AddInMemoryCollection(hasMail ? mail.Settings : []).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddDueSweep()
        .AddOutboxProcessing()
        .BuildServiceProvider(validateScopes: true);
}
