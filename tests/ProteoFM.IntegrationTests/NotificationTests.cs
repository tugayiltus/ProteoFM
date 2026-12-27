using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the worker takes the events and reminders of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class NotificationTests(DatabaseFixture database, MailFixture mail)
    : WorkOrderTestBase(database), IClassFixture<MailFixture>
{
    private Person tech = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        tech = await SignInAsync("tech", Role.Technician);

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Fact]
    public async Task AnAssignmentReachesThePersonInTheAppAndByMail()
    {
        var id = await CreateWorkAsync(tech.Member);

        await DeliverAsync();

        var row = Assert.Single(await ListAsync(tech));
        Assert.Equal("Assigned", TextOf(row, "kind"));
        Assert.Equal("Admin", TextOf(row, "actorName"));
        Assert.Equal("Pump leaks", TextOf(row, "title"));
        Assert.Equal(id, row.GetProperty("workOrderId").GetGuid());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("readAt").ValueKind);
        Assert.Equal(1, await UnreadAsync(tech));
        var sent = Assert.Single(await mail.WaitAsync(tech.Email, 1));
        Assert.Contains($"https://fm.example.test/work-orders/{id}", sent.Text, StringComparison.Ordinal);
        Assert.Contains("Pump leaks", sent.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EachPersonWhoGetsTheWorkIsTold()
    {
        var second = await SignInAsync("second", Role.Technician);
        var id = await CreateWorkAsync(tech.Member);
        await DeliverAsync();
        await AssignAsync(id, second.Member);
        await DeliverAsync();
        await AssignAsync(id, tech.Member);
        await DeliverAsync();

        Assert.Equal(["Assigned", "Assigned"], (await ListAsync(tech)).Select(row => TextOf(row, "kind")));
        Assert.Equal(["Assigned"], (await ListAsync(second)).Select(row => TextOf(row, "kind")));
    }

    [Fact]
    public async Task AnEventThatIsDeliveredTwiceGivesOneNotification()
    {
        await CreateWorkAsync(tech.Member);
        await DeliverAsync();
        await Organization.ExecuteAsync(
            "DELETE FROM platform.outbox_deliveries WHERE tenant_id = $1", Organization.Id);
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET processed_at = NULL WHERE tenant_id = $1 AND type = $2",
            Organization.Id, Notifier.RequestedEvent);

        await DeliverAsync();

        Assert.Equal(2, (int)(await Organization.ExecuteAsync(
            "SELECT attempts FROM platform.outbox WHERE tenant_id = $1 AND type = $2",
            Organization.Id, Notifier.RequestedEvent))!);
        Assert.Single(await ListAsync(tech));
        await mail.WaitAsync(tech.Email, 1);
    }

    [Fact]
    public async Task ReadingTouchesOnlyOnesOwn()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var id = await CreateWorkAsync(tech.Member);
        await CommentAsync(Admin, id, "Both.", tech.Member, planner.Member);
        await DeliverAsync();
        var mine = (await ListAsync(tech))[0].GetProperty("id").GetGuid();

        Assert.Equal(NotFound, (await planner.Client.PostAsync($"notifications/{mine}/read", new { })).Refusal);
        Assert.Equal(2, await UnreadAsync(tech));
        Assert.Equal(HttpStatusCode.NoContent, (await tech.Client.PostAsync($"notifications/{mine}/read", new { })).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await tech.Client.PostAsync($"notifications/{mine}/read", new { })).Status);
        Assert.Equal(1, await UnreadAsync(tech));
        Assert.Single(ItemsOf(await tech.Client.ReadAsync("notifications?unreadOnly=true")));
        Assert.Equal(HttpStatusCode.NoContent, (await tech.Client.PostAsync("notifications/read-all", new { })).Status);
        Assert.Equal(0, await UnreadAsync(tech));
        Assert.Equal(1, await UnreadAsync(planner));
    }

    [Fact]
    public async Task ALostRightHidesTextAndLink()
    {
        var team = await CreateTeamAsync(tech.Member);
        var id = await CreateWorkAsync(tech.Member, team);
        await DeliverAsync();
        await AssignAsync(id, null, null);

        var response = await tech.Client.GetAsync("notifications");

        var row = Assert.Single(ItemsOf(response.Body));
        Assert.All(
            ["workOrderId", "number", "title", "actorName"],
            name => Assert.Equal(JsonValueKind.Null, row.GetProperty(name).ValueKind));
        Assert.DoesNotContain("Pump", response.Body.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(id.ToString(), response.Body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhoLostTheRightBeforeTheDeliveryGetsNothing()
    {
        var id = await CreateWorkAsync(tech.Member);
        await AssignAsync(id, null);

        await DeliverAsync();

        Assert.Empty(await ListAsync(tech));
        Assert.Empty(await mail.ReadAsync(tech.Email));
    }

    [Fact]
    public async Task WhoLostTheRightBeforeTheMailGetsNone()
    {
        var id = await CreateWorkAsync(tech.Member);
        await using (var worker = CreateWorker())
        {
            // The first round makes the notification and asks for the mail. The second would send it.
            await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token);
        }

        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = 'notification.mail_requested' "
            + "AND processed_at IS NULL", Organization.Id));
        await AssignAsync(id, null);
        await DeliverAsync();

        Assert.Empty(await mail.ReadAsync(tech.Email));
    }

    [Theory]
    [InlineData("comments", "Commented")]
    [InlineData("mentions", "Mentioned")]
    [InlineData("overdue", "Reminder")]
    [InlineData("status", "Assigned")]
    public async Task EachPreferenceStopsOnlyItsOwnKind(string off, string stopped)
    {
        await PreferAsync(tech, off);

        await CauseEveryKindAsync();
        await DeliverAsync();

        string[] all = ["Assigned", "Commented", "Mentioned", "Reminder"];
        Assert.Equal(all.Where(kind => kind != stopped), (await ListAsync(tech)).Select(row => TextOf(row, "kind")).Order());
        await mail.WaitAsync(tech.Email, 3);
    }

    [Fact]
    public async Task WithoutTheMailPreferenceEverythingStaysInTheApp()
    {
        await PreferAsync(tech, "email");

        await CauseEveryKindAsync();
        await DeliverAsync();

        Assert.Equal(4, (await ListAsync(tech)).Count);
        Assert.Empty(await mail.ReadAsync(tech.Email));
    }

    [Fact]
    public async Task PreferencesAreOnUntilSomebodyChangesTheirOwn()
    {
        var other = await SignInAsync("other", Role.Technician);

        Assert.All(
            (await tech.Client.ReadAsync("notification-preferences")).EnumerateObject(),
            preference => Assert.True(preference.Value.GetBoolean()));
        await PreferAsync(tech, "comments");
        await PreferAsync(tech, "email");

        var saved = await tech.Client.ReadAsync("notification-preferences");
        Assert.Equal(["email"], saved.EnumerateObject().Where(row => !row.Value.GetBoolean()).Select(row => row.Name));
        Assert.True((await other.Client.ReadAsync("notification-preferences")).GetProperty("email").GetBoolean());
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await tech.Client.PutAsync("notification-preferences", new { comments = true })).Status);
    }

    [Fact]
    public async Task AMailServerThatIsDownLeavesTheNotification()
    {
        await CreateWorkAsync(tech.Member);

        await DeliverAsync(new Dictionary<string, string?> { ["Mail:Host"] = "127.0.0.1", ["Mail:Port"] = "1" });

        Assert.Single(await ListAsync(tech));
        Assert.Equal(true, await Organization.ExecuteAsync(
            "SELECT processed_at IS NULL AND attempts = 1 AND last_error IS NOT NULL FROM platform.outbox "
            + "WHERE tenant_id = $1 AND type = 'notification.mail_requested'", Organization.Id));

        Api.Clock.Advance(TimeSpan.FromHours(1));
        await DeliverAsync();
        await mail.WaitAsync(tech.Email, 1);
        Assert.Single(await ListAsync(tech));
    }

    [Theory]
    [InlineData("tr", null, "Size bir iş atandı")]
    [InlineData(null, "de", "Ihnen wurde eine Arbeit zugewiesen")]
    public async Task TheMailIsInTheLanguageOfThePersonOrElseOfTheOrganization(
        string? person, string? organization, string expected)
    {
        await Organization.ExecuteAsync(
            "UPDATE identity.users SET locale = $1::text WHERE normalized_user_name = $2",
            person ?? (object)DBNull.Value, tech.Email.ToUpperInvariant());
        await Organization.ExecuteAsync(
            "UPDATE platform.tenants SET default_locale = $1 WHERE id = $2", organization ?? "en", Organization.Id);
        await CreateWorkAsync(tech.Member);

        await DeliverAsync();

        Assert.Contains(expected, Assert.Single(await mail.WaitAsync(tech.Email, 1)).Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARequesterLearnsTheResultInThePortal()
    {
        var requester = await SignInAsync("requester", Role.Requester);
        var approved = await RequestAsync(requester.Client);
        var rejected = await RequestAsync(requester.Client);
        await ActAsync(Admin, approved, "approve", version => new
        {
            version,
            priority = "Low",
            workTypeId = WorkType,
            assignment = new { assigneeId = tech.Member },
        });
        await ActAsync(Admin, rejected, "reject", version => new { version, reason = "Not ours." });

        await DeliverAsync();

        var rows = await ListAsync(requester);
        Assert.Equal(["RequestApproved", "RequestRejected"], rows.Select(row => TextOf(row, "kind")).Order());
        Assert.All(rows, row => Assert.Equal("Lamp is dark", TextOf(row, "title")));

        // The portal does not say who decided.
        Assert.All(rows, row => Assert.Null(TextOf(row, "actorName")));
        Assert.Equal(["Assigned"], (await ListAsync(tech)).Select(row => TextOf(row, "kind")));
        var mails = await mail.WaitAsync(requester.Email, 2);
        Assert.Contains(
            mails, sent => sent.Text.Contains($"https://fm.example.test/portal/requests/{approved}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheReviewReachesPlannerAndWorker()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var id = await CreateWorkAsync(tech.Member);
        await ActAsync(tech.Client, id, "start");
        await SubmitAsync(id);
        await ActAsync(planner.Client, id, "return", version => new { version, reason = "It still leaks." });
        await SubmitAsync(id);
        await ActAsync(planner.Client, id, "close");
        await ActAsync(planner.Client, id, "reopen", version => new { version, reason = "It leaks again." });
        await ActAsync(planner.Client, id, "cancel", version => new { version, reason = "The pump was replaced." });

        await DeliverAsync();

        Assert.Equal(["Submitted", "Submitted"], (await ListAsync(planner)).Select(row => TextOf(row, "kind")));
        Assert.Equal(
            ["Assigned", "Cancelled", "Closed", "Reopened", "Returned"],
            (await ListAsync(tech)).Select(row => TextOf(row, "kind")).Order());
    }

    [Fact]
    public async Task NobodyIsToldWhatTheyDidThemselves()
    {
        var team = await CreateTeamAsync(tech.Member);
        var id = await CreateWorkAsync(team: team);
        await ActAsync(tech.Client, id, "claim");
        await CommentAsync(tech.Client, id);

        await DeliverAsync();

        Assert.Empty(await ListAsync(tech));
    }

    [Fact]
    public async Task ACommentReachesEverybodyWhoTookPart()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var silent = await SignInAsync("silent", Role.Planner);
        var id = await CreateWorkAsync(tech.Member);
        await CommentAsync(planner.Client, id, "First.");
        await CommentAsync(tech.Client, id, "Second.", planner.Member);

        await DeliverAsync();

        Assert.Equal(["Mentioned"], (await ListAsync(planner)).Select(row => TextOf(row, "kind")));
        Assert.Equal(["Assigned", "Commented"], (await ListAsync(tech)).Select(row => TextOf(row, "kind")).Order());
        Assert.Empty(await ListAsync(silent));
    }

    [Fact]
    public async Task AReminderComesOnceAtItsTime()
    {
        var id = await CreateWorkAsync(tech.Member, remindAt: Api.Clock.GetUtcNow().AddHours(1));
        Assert.Equal(
            Api.Clock.GetUtcNow().AddHours(1),
            (await Admin.ReadAsync($"work-orders/{id}")).GetProperty("remindAt").GetDateTimeOffset(), TimeSpan.FromSeconds(1));
        var version = (await Admin.ReadAsync($"work-orders/{id}")).GetProperty("version").GetInt32();

        Assert.Equal(0, await RemindAsync());
        Api.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, (await Task.WhenAll(RemindAsync(), RemindAsync())).Sum());
        Assert.Equal(0, await RemindAsync());
        await DeliverAsync();

        Assert.Equal(["Assigned", "Reminder"], (await ListAsync(tech)).Select(row => TextOf(row, "kind")).Order());

        // The form that somebody has open stays valid.
        Assert.Equal(version, (await Admin.ReadAsync($"work-orders/{id}")).GetProperty("version").GetInt32());
        var moved = await ChangeReminderAsync(id, Api.Clock.GetUtcNow().AddHours(1));
        Assert.Equal(HttpStatusCode.OK, moved.Status);
        Api.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, await RemindAsync());
        await DeliverAsync();
        Assert.Equal(2, (await ListAsync(tech)).Count(row => TextOf(row, "kind") == "Reminder"));
    }

    [Fact]
    public async Task AWorkerLeavesAReminderThatAnotherOneHolds()
    {
        var id = await CreateWorkAsync(tech.Member, remindAt: Api.Clock.GetUtcNow());
        await using (var other = await DatabaseFixture.OpenAsync(Database.SuperuserConnection))
        await using (var transaction = await other.BeginTransactionAsync(Token))
        {
            await using var hold = new NpgsqlCommand("SELECT 1 FROM org.work_orders WHERE id = $1 FOR UPDATE", other);
            hold.Parameters.Add(new NpgsqlParameter { Value = id });
            await hold.ExecuteNonQueryAsync(Token);

            Assert.Equal(0, await RemindAsync());
        }

        Assert.Equal(1, await RemindAsync());
        Assert.Equal(0, await RemindAsync());
    }

    [Fact]
    public async Task TheReminderOfSomebodyWhoLostTheRightGoesToThePlanners()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        await CreateWorkAsync(tech.Member, remindAt: Api.Clock.GetUtcNow().AddMinutes(5));
        await Organization.ExecuteAsync(
            "DELETE FROM identity.role_assignments WHERE tenant_id = $1 AND membership_id = $2", Organization.Id, tech.Member);

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(1, await RemindAsync());
        await DeliverAsync();

        Assert.Equal(["Reminder"], (await ListAsync(planner)).Select(row => TextOf(row, "kind")));
        Assert.Empty(await mail.ReadAsync(tech.Email));
    }

    [Fact]
    public async Task WithoutAPlannerWhoeverMayManageWorkIsTold()
    {
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        await CreateWorkAsync(remindAt: Api.Clock.GetUtcNow());

        await RemindAsync();
        await DeliverAsync();

        Assert.Equal(["Reminder"], (await ListAsync(manager)).Select(row => TextOf(row, "kind")));
        Assert.Empty(await ListAsync(tech));
    }

    /// <summary>The only planner may not see the work, so the notice goes on to somebody who may.</summary>
    [Fact]
    public async Task APlannerWithALimitDoesNotKeepTheNoticeFromTheOthers()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        await Organization.ExecuteAsync(
            "INSERT INTO org.work_type_grants (tenant_id, membership_id, work_type_id, created_at) "
            + "SELECT tenant_id, $1, id, now() FROM org.work_types WHERE tenant_id = $2 AND key = 'calibration'",
            planner.Member, Organization.Id);
        await CreateWorkAsync(remindAt: Api.Clock.GetUtcNow());

        await RemindAsync();
        await DeliverAsync();

        Assert.Equal(["Reminder"], (await ListAsync(manager)).Select(row => TextOf(row, "kind")));
        Assert.Empty(await ListAsync(planner));
    }

    /// <summary>The only planner is in none of the teams of the category, so the notice goes on to somebody who is.</summary>
    [Theory]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Technician)]
    public async Task APlannerOutsideTheTeamsDoesNotKeepTheNoticeFromThem(Role role)
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var inside = await SignInAsync("inside", role);
        await CreateSensitiveWorkAsync(inside.Member, remindAt: Api.Clock.GetUtcNow());

        await RemindAsync();
        await DeliverAsync();

        Assert.Equal(["Reminder"], (await ListAsync(inside)).Select(row => TextOf(row, "kind")));
        Assert.Empty(await ListAsync(planner));
        Assert.Empty(await ListAsync(tech));
    }

    /// <summary>The level names the administrator of the site. That one may not see the work, so its planner hears of it.</summary>
    [Fact]
    public async Task AnEscalationToSomebodyOutsideTheTeamsGoesToThePlannerInside()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var inside = await SignInAsync("inside", Role.Planner);
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        await PromiseAsync((25, ["FacilityAdmin"]));
        await CreateSensitiveWorkAsync(inside.Member);

        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await RunDueAsync();
        await DeliverAsync();

        Assert.Single(await EscalatedAsync(inside));
        Assert.Empty(await EscalatedAsync(planner));
        Assert.Empty(await EscalatedAsync(manager));
    }

    [Fact]
    public async Task ReminderOfOpenWorkGoesToThePlannerAndFinishedWorkHasNone()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        await CreateWorkAsync(remindAt: Api.Clock.GetUtcNow().AddMinutes(5));
        var cancelled = await CreateWorkAsync(remindAt: Api.Clock.GetUtcNow().AddMinutes(5));
        await ActAsync(Admin, cancelled, "cancel", version => new { version, reason = "Not needed." });

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await RemindAsync();
        await DeliverAsync();

        Assert.Equal(["Reminder"], (await ListAsync(planner)).Select(row => TextOf(row, "kind")));
        Assert.Empty(await ListAsync(manager));
        Assert.Equal(0, await RemindAsync());
    }

    [Fact]
    public async Task EachLevelOfAnEscalationTellsItsPeopleOnce()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        await PromiseAsync((25, ["Assignee", "Planner"]), (50, ["FacilityAdmin"]));
        var id = await CreateWorkAsync(tech.Member);

        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await RunDueAsync();
        await RunDueAsync();
        await DeliverAsync();

        var row = Assert.Single(await EscalatedAsync(tech));
        Assert.Equal(id, row.GetProperty("workOrderId").GetGuid());
        Assert.Null(TextOf(row, "actorName"));
        Assert.Single(await EscalatedAsync(planner));
        Assert.Empty(await EscalatedAsync(manager));

        Api.Clock.Advance(TimeSpan.FromMinutes(60));
        await RunDueAsync();
        await RunDueAsync();
        await DeliverAsync();

        Assert.Single(await EscalatedAsync(tech));
        Assert.Single(await EscalatedAsync(planner));
        Assert.Single(await EscalatedAsync(manager));
    }

    [Fact]
    public async Task AnEscalationByHandTellsPlannersAndAdministratorsButNotWhoeverRaisedIt()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var colleague = await SignInAsync("colleague", Role.Planner);
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        var id = await CreateWorkAsync(tech.Member);
        var body = new { version = 1, reason = "Water in the lift." };
        var key = Guid.NewGuid().ToString();

        var first = await planner.Client.PostAsync($"work-orders/{id}/escalate", body, key);
        var repeated = await planner.Client.PostAsync($"work-orders/{id}/escalate", body, key);
        await DeliverAsync();

        Assert.Equal(HttpStatusCode.OK, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), repeated.Refusal);
        Assert.NotNull(TextOf(Assert.Single(await EscalatedAsync(colleague)), "actorName"));
        Assert.Single(await EscalatedAsync(manager));
        Assert.Single(await EscalatedAsync(new Person(Admin, Guid.Empty, "")));
        Assert.Empty(await EscalatedAsync(planner));
        Assert.Empty(await EscalatedAsync(tech));
    }

    [Fact]
    public async Task AnEscalationDoesNotReachPeopleWhoMayNotSeeTheWork()
    {
        var former = await SignInAsync("former", Role.Planner);
        var elsewhere = await SignInAsync("elsewhere", Role.FacilityAdmin);
        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        var other = await Admin.AddFacilityAsync("OTHER");
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", other, elsewhere.Member);
        await PromiseAsync((25, ["Assignee", "Planner", "FacilityAdmin"]));

        // Whoever entered the work counts as its planner, but has no role any more. The technician lost theirs too.
        var id = await CreateWorkAsync(tech.Member, planner: former.Client);
        await DeliverAsync();
        await Organization.ExecuteAsync(
            "DELETE FROM identity.role_assignments WHERE membership_id IN ($1, $2)", former.Member, tech.Member);
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await RunDueAsync();
        await ActAsync(Admin, id, "escalate", version => new { version, reason = "Water in the lift." });
        await DeliverAsync();

        Assert.Equal(2L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.escalations WHERE work_order_id = $1", id));
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.notifications n JOIN identity.memberships m ON m.user_id = n.user_id "
            + "AND m.tenant_id = n.tenant_id WHERE n.kind = 'Escalated' AND m.id IN ($1, $2, $3)",
            former.Member, tech.Member, elsewhere.Member));
        Assert.Equal(2, (await EscalatedAsync(manager)).Count);
    }

    [Fact]
    public async Task WorkOfARecurrenceTellsItsPersonOnceAndIsEscalatedLikeOtherWork()
    {
        await PromiseAsync((25, ["Assignee"]));
        await RepeatDailyAsync(await CreateWorkAsync(tech.Member));
        await DeliverAsync();

        // The sessions end during this time.
        Api.Clock.Advance(TimeSpan.FromDays(2));
        await RepeatAsync();
        await RepeatAsync();
        await DeliverAsync();
        var made = await MadeAsync();
        tech = tech with { Client = new OrganizationClient(await Api.SignInAsync(Organization, tech.Email), Organization) };

        var row = Assert.Single(await ListOfAsync(tech, made));
        Assert.Equal("Assigned", TextOf(row, "kind"));
        Assert.Null(TextOf(row, "actorName"));

        // The worker copied the levels when it made the work.
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await RunDueAsync();
        await RunDueAsync();
        await DeliverAsync();
        Assert.Equal(["Assigned", "Escalated"], (await ListOfAsync(tech, made)).Select(item => TextOf(item, "kind")).Order());
    }

    [Fact]
    public async Task WorkOfARecurrenceDoesNotReachAPersonWhoLostTheRight()
    {
        await RepeatDailyAsync(await CreateWorkAsync(tech.Member));
        await DeliverAsync();
        Api.Clock.Advance(TimeSpan.FromDays(2));
        await RepeatAsync();
        var made = await MadeAsync();
        await Organization.ExecuteAsync(
            "DELETE FROM identity.role_assignments WHERE membership_id = $1", tech.Member);

        await DeliverAsync();

        Assert.Equal(tech.Member, await Organization.ExecuteAsync(
            "SELECT assignee_id FROM org.work_orders WHERE id = $1", made));
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.notifications WHERE work_order_id = $1", made));
    }

    private static async Task<IReadOnlyList<JsonElement>> EscalatedAsync(Person person) =>
        [.. (await ListAsync(person)).Where(row => TextOf(row, "kind") == "Escalated")];

    private static async Task<IReadOnlyList<JsonElement>> ListOfAsync(Person person, Guid work) =>
        [.. (await ListAsync(person)).Where(row => row.GetProperty("workOrderId").GetGuid() == work)];

    private static async Task<IReadOnlyList<JsonElement>> ListAsync(Person person) =>
        ItemsOf(await person.Client.ReadAsync("notifications"));

    private static async Task<int> UnreadAsync(Person person) =>
        (await person.Client.ReadAsync("notifications/unread-count")).GetProperty("count").GetInt32();

    private static async Task PreferAsync(Person person, string off)
    {
        var saved = await person.Client.PutAsync("notification-preferences", new
        {
            comments = off != "comments",
            mentions = off != "mentions",
            overdue = off != "overdue",
            status = off != "status",
            email = off != "email",
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
    }

    /// <summary>One event for each preference that decides about a kind.</summary>
    private async Task CauseEveryKindAsync()
    {
        var id = await CreateWorkAsync(tech.Member, remindAt: Api.Clock.GetUtcNow());
        await CommentAsync(Admin, id);

        // Open work of a team has no other tie to the person than the mention.
        var open = await CreateWorkAsync(team: await CreateTeamAsync(tech.Member));
        await CommentAsync(Admin, open, "Look.", tech.Member);
        await RemindAsync();
    }

    private Task<Answer> SubmitAsync(Guid id) =>
        ActAsync(tech.Client, id, "submit", version => new { version, solution = "New seal." });

    private async Task<Answer> ChangeReminderAsync(Guid id, DateTimeOffset remindAt)
    {
        var work = await Admin.ReadAsync($"work-orders/{id}");
        return await Admin.PutAsync($"work-orders/{id}", new
        {
            version = work.GetProperty("version").GetInt32(),
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            remindAt,
        });
    }

    /// <summary>Open work of a team with one person. The category is closed to everybody else.</summary>
    private async Task CreateSensitiveWorkAsync(Guid handler, DateTimeOffset? remindAt = null)
    {
        var category = (await Admin.PostAsync("request-categories", new { name = "Private", priority = "High" })).Id;
        var team = await CreateTeamAsync(handler);
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            categoryId = category,
            priority = "Medium",
            title = "The safe stands open",
            description = "In the back office.",
            remindAt,
            assignment = new { teamId = team },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category, team)).Status);
    }

    private async Task<int> RemindAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        var count = await worker.GetRequiredService<ReminderSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be sent", StringComparison.Ordinal));
        return count;
    }

    /// <summary>Promises to finish work in 240 minutes, around the clock, with these escalation levels.</summary>
    private async Task PromiseAsync(params (int Percent, string[] Recipients)[] levels)
    {
        var calendar = await Admin.PostAsync("sla/calendars", new
        {
            name = "Always",
            timeZone = "UTC",
            hours = Enum.GetNames<DayOfWeek>().Select(day => new { day, fromMinute = 0, toMinute = 1440 }),
            holidays = Array.Empty<string>(),
        });
        await PublishAsync($"sla/calendars/{calendar.Id}");
        var policy = await Admin.PostAsync("sla/policies", new
        {
            facilityId = (Guid?)null,
            calendarSeriesId = calendar.Id,
            targets = new[] { new { priority = "Medium", responseMinutes = 60, resolutionMinutes = 240 } },
            pausingReasons = Array.Empty<string>(),
        });
        await PublishAsync($"sla/policies/{policy.Id}");
        var rules = await Admin.PostAsync("escalation-rule-sets", new
        {
            facilityId = (Guid?)null,
            levels = levels.Select(level => new { percent = level.Percent, recipients = level.Recipients }),
        });
        Assert.Equal(HttpStatusCode.Created, rules.Status);
    }

    private async Task PublishAsync(string path) =>
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync($"{path}/publish", new { version = 1 })).Status);

    private async Task RepeatDailyAsync(Guid id) => Assert.Equal(
        HttpStatusCode.OK,
        (await Admin.PutAsync(
            $"work-orders/{id}/recurrence",
            new { version = 0, mode = "Calendar", unit = "Day", every = 1, localMinute = 360, endsOn = (string?)null })).Status);

    /// <summary>The only work that a recurrence made here.</summary>
    private async Task<Guid> MadeAsync() => Assert.Single((Guid[])(await Organization.ExecuteAsync(
        "SELECT coalesce(array_agg(id), '{}') FROM org.work_orders WHERE tenant_id = $1 AND recurs_from_id IS NOT NULL",
        Organization.Id))!);

    private Task RunDueAsync() => RunAsync(worker => worker.GetRequiredService<DueSweep>().RunAsync(Token));

    private Task RepeatAsync() => RunAsync(worker => worker.GetRequiredService<RecurrenceSweep>().RunAsync(Token));

    private async Task RunAsync(Func<ServiceProvider, Task> sweep)
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await sweep(worker);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be", StringComparison.Ordinal));
    }

    private async Task DeliverAsync(Dictionary<string, string?>? settings = null)
    {
        await using var worker = CreateWorker(settings);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    private ServiceProvider CreateWorker(Dictionary<string, string?>? settings = null) => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings)
            .AddInMemoryCollection(settings ?? []).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddOutboxProcessing()
        .AddDueSweep()
        .BuildServiceProvider(validateScopes: true);
}
