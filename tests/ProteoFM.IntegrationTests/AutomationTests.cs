using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The rules of an organization (ADR-0065): trigger, condition and one action. Runs alone, because the worker takes the
/// events of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class AutomationTests(DatabaseFixture database, MailFixture mail)
    : WorkOrderTestBase(database), IClassFixture<MailFixture>
{
    private const string Rules = "automation-rules";
    private const string Raised = "automation.raised";
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private Person tech = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        tech = await SignInAsync("tech", Role.Technician);

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Fact]
    public async Task ARuleGivesNewWorkToATechnician()
    {
        var before = await CreateWorkAsync();
        var rule = await PublishAsync(Assign(tech.Member));
        var work = await CreateWorkAsync();

        await DeliverAsync();

        // Work from before the rule is left alone.
        Assert.Equal("Open", await StatusAsync(before));
        var row = await Admin.ReadAsync($"work-orders/{work}");
        Assert.Equal("Assigned", TextOf(row, "status"));
        Assert.Contains(ItemsOf(await tech.Client.ReadAsync("work-orders")), item => item.GetProperty("id").GetGuid() == work);
        var run = Assert.Single(await RunsAsync(rule));
        Assert.Equal("Done", TextOf(run, "outcome"));
        Assert.Equal(1, run.GetProperty("number").GetInt32());
        Assert.Equal(work, run.GetProperty("workOrder").GetProperty("id").GetGuid());
    }

    /// <summary>The last part of the card: the same event and rule version is processed once.</summary>
    [Fact]
    public async Task TheSameEventAndVersionRunOnce()
    {
        var rule = await PublishAsync(FollowUp("Check the pump"));
        await CreateWorkAsync();
        await DeliverAsync();
        Assert.Equal(2, await CountWorkAsync());

        // The event comes again: once without the mark of its delivery, and once directly to the consumer.
        await Organization.ExecuteAsync("DELETE FROM platform.outbox_deliveries WHERE tenant_id = $1", Organization.Id);
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET processed_at = NULL WHERE tenant_id = $1 AND type = $2", Organization.Id, Raised);
        await DeliverAsync();
        await HandAgainAsync();

        Assert.Equal(2, await CountWorkAsync());
        Assert.Single(await RunsAsync(rule));

        // The database refuses a second run, too.
        var refused = await Assert.ThrowsAsync<PostgresException>(() => Organization.ExecuteAsync(
            "INSERT INTO org.rule_runs (tenant_id, id, version_id, event_id, work_order_id, outcome, created_at) "
            + "SELECT tenant_id, gen_random_uuid(), version_id, event_id, work_order_id, outcome, created_at "
            + "FROM org.rule_runs WHERE tenant_id = $1", Organization.Id));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
    }

    /// <summary>The follow-up is new work and fits the rule itself. Without the exception it would never end.</summary>
    [Fact]
    public async Task WhatARuleDoesStartsNoOtherRule()
    {
        await PublishAsync(FollowUp("Check the pump"));
        var changed = await PublishAsync(Assign(tech.Member, "StatusChanged"), "Second");
        await CreateWorkAsync();

        await DeliverAsync();

        Assert.Equal(2, await CountWorkAsync());
        Assert.Empty(await RunsAsync(changed));
        Assert.Equal(1, await CountEventsAsync());
    }

    [Fact]
    public async Task AFollowUpStandsInTheSamePlaceAndNamesItsSource()
    {
        var team = await CreateTeamAsync(tech.Member);
        var rule = await PublishAsync(new
        {
            trigger = "WorkCreated",
            condition = new { workTypeId = WorkType },
            action = new
            {
                kind = "FollowUp",
                followUp = new
                {
                    title = "Check the pump",
                    description = "One week later.",
                    workTypeId = WorkType,
                    priority = "Low",
                    dueInDays = 7,
                    target = new { teamId = team },
                },
            },
        });
        var source = await Admin.ReadAsync($"work-orders/{await CreateWorkAsync()}");
        await DeliverAsync();

        var run = Assert.Single(await RunsAsync(rule));
        var made = await Admin.ReadAsync($"work-orders/{run.GetProperty("made").GetProperty("id").GetGuid()}");
        Assert.Equal(("Check the pump", "Low"), (TextOf(made, "title"), TextOf(made, "priority")));
        Assert.Contains(TextOf(source, "number")!, TextOf(made, "description"), StringComparison.Ordinal);
        Assert.EndsWith("One week later.", TextOf(made, "description"), StringComparison.Ordinal);
        Assert.Equal(Api.Clock.GetUtcNow().AddDays(7), made.GetProperty("dueAt").GetDateTimeOffset(), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task AChangeOfTheStateTellsThePlannersOnce()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var rule = await PublishAsync(new
        {
            trigger = "StatusChanged",
            condition = new { status = "InProgress" },
            action = Tell("Planner", "Planner"),
        });
        var work = await CreateWorkAsync(tech.Member);
        await ActAsync(tech.Client, work, "start");
        await DeliverAsync();

        Assert.Equal("Done", TextOf(Assert.Single(await RunsAsync(rule)), "outcome"));
        var notice = Assert.Single(
            ItemsOf(await planner.Client.ReadAsync("notifications")), row => TextOf(row, "kind") == "RuleNotice");
        Assert.Equal(work, notice.GetProperty("workOrderId").GetGuid());
        Assert.Contains(await mail.WaitAsync(planner.Email, 1), sent => sent.Text.Contains("Pump leaks", StringComparison.Ordinal));
    }

    /// <summary>A rule asks what a person would be asked. A refusal stands in the history and changes nothing.</summary>
    [Fact]
    public async Task ARefusedActionStandsInTheHistory()
    {
        var rule = await PublishAsync(Assign(tech.Member));
        var stranger = await PublishAsync(Notify("Assignee"), "Nobody");
        await LimitToAsync(tech.Member, "calibration");
        var work = await CreateWorkAsync();
        await DeliverAsync();

        Assert.Equal(("Refused", "work_order.wrong_target"), Of(Assert.Single(await RunsAsync(rule))));
        Assert.Equal(("Refused", "automation.nobody"), Of(Assert.Single(await RunsAsync(stranger))));
        Assert.Equal("Open", await StatusAsync(work));
    }

    /// <summary>Work of a sensitive category goes only to its teams, whoever hands it on.</summary>
    [Fact]
    public async Task ARuleKeepsToTheTeamsOfASensitiveCategory()
    {
        var requester = await SignInAsync("asker", Role.Requester);
        var rule = await PublishAsync(Assign(tech.Member, "StatusChanged"));
        var request = await RequestAsync(requester.Client);
        var category = (Guid)(await Organization.ExecuteAsync(
            "SELECT category_id FROM org.work_orders WHERE id = $1", request))!;
        var team = await CreateTeamAsync(await Admin.MemberAsync(Organization.AdminEmail));
        var closed = await MakeSensitiveAsync(category, team);
        Assert.True(closed.Status == HttpStatusCode.OK, $"{closed.Status} {closed.Body}");
        await ActAsync(Admin, request, "approve", version => new
        {
            version,
            priority = "Medium",
            workTypeId = WorkType,
            assignment = new { },
        });
        await DeliverAsync();

        Assert.Equal(("Refused", "work_order.wrong_target"), Of(Assert.Single(await RunsAsync(rule))));
        Assert.Equal("Open", await StatusAsync(request));
    }

    /// <summary>The rule has the rights of the person who published it, as they are when it runs.</summary>
    [Fact]
    public async Task ARuleEndsWithTheRightsOfItsPublisher()
    {
        var second = await SignInAsync("second", Role.OrgAdmin);
        var rule = await CreateAsync("First", Assign(tech.Member));
        var published = await second.Client.PostAsync($"{Rules}/{rule}/publish", new { version = 1 });
        Assert.True(published.Status == HttpStatusCode.OK, $"{published.Status} {published.Body}");
        await Organization.DeactivateMemberAsync(second.Email);
        await CreateWorkAsync();
        await DeliverAsync();

        Assert.Equal(("Refused", "automation.publisher"), Of(Assert.Single(await RunsAsync(rule))));
    }

    [Fact]
    public async Task AStoppedRuleDoesNothingAndAnOldVersionEnds()
    {
        var rule = await PublishAsync(Assign(tech.Member));
        var work = await CreateWorkAsync();
        var stopped = await Admin.PostAsync($"{Rules}/{rule}/disable", new { version = 2 });
        Assert.Equal(HttpStatusCode.OK, stopped.Status);
        Assert.False(stopped.Body.GetProperty("isActive").GetBoolean());
        await DeliverAsync();
        await CreateWorkAsync();
        await DeliverAsync();

        // Only the event from before the stop knows the rule.
        Assert.Equal(("Refused", "automation.not_in_force"), Of(Assert.Single(await RunsAsync(rule))));
        Assert.Equal("Open", await StatusAsync(work));
        Assert.Equal(
            (HttpStatusCode.Conflict, "automation.not_in_force"),
            (await Admin.PostAsync($"{Rules}/{rule}/disable", new { version = 3 })).Refusal);
    }

    [Fact]
    public async Task APublishedVersionNeverChanges()
    {
        var rule = await PublishAsync(Assign(tech.Member));
        var changed = await Admin.PutAsync(
            $"{Rules}/{rule}", new { name = "Renamed", definition = FollowUp("Check"), version = 2 });
        Assert.Equal(HttpStatusCode.OK, changed.Status);

        // The draft changed, the version that runs did not.
        var work = await CreateWorkAsync();
        await DeliverAsync();
        Assert.Equal("Assigned", await StatusAsync(work));
        Assert.Equal(["1 First Assign"], await VersionsAsync(rule));

        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync($"{Rules}/{rule}/publish", new { version = 3 })).Status);
        Assert.Equal(["2 Renamed FollowUp", "1 First Assign"], await VersionsAsync(rule));
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        foreach (var statement in new[] { "UPDATE org.automation_versions SET name = 'X'", "DELETE FROM org.automation_versions" })
        {
            await using var command = new NpgsqlCommand(statement, connection);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
        }
    }

    [Fact]
    public async Task ATrialAnswersAndWritesNothing()
    {
        var done = await CreateWorkAsync(tech.Member);
        var open = await CreateWorkAsync();
        var before = await FootprintAsync();

        var trial = await Admin.PostAsync($"{Rules}/simulate", new { definition = Assign(tech.Member) });

        Assert.True(trial.Status == HttpStatusCode.OK, $"{trial.Status} {trial.Body}");
        Assert.Equal((2, 2), (trial.Body.GetProperty("checked").GetInt32(), trial.Body.GetProperty("fitting").GetInt32()));
        var rows = ItemsOf(trial.Body).ToDictionary(
            row => row.GetProperty("workOrder").GetProperty("id").GetGuid(), row => TextOf(row, "refusal"));
        Assert.Null(rows[open]);
        Assert.Equal("automation.already_there", rows[done]);
        Assert.Empty(ItemsOf((await Admin.PostAsync($"{Rules}/simulate", new
        {
            definition = new
            {
                trigger = "WorkCreated",
                condition = new { priority = "VeryHigh" },
                action = Tell("OrgAdmin"),
            },
        })).Body));
        Assert.Equal(before, await FootprintAsync());
        Assert.Empty((await Admin.ReadAsync(Rules)).EnumerateArray());
    }

    [Fact]
    public async Task ARuleNamesOnlyWhatIsThereAndHasOneWholeAction()
    {
        var strange = await Admin.PostAsync(Rules, new { name = "R", definition = Assign(Guid.NewGuid()) });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), strange.Refusal);
        foreach (var action in new object[]
        {
            new { kind = "Assign" }, new { kind = "Notify", recipients = Array.Empty<string>() },
            new { kind = "Assign", target = new { assigneeId = tech.Member, teamId = Guid.NewGuid() } },
        })
        {
            var half = await Admin.PostAsync(
                Rules, new { name = "R", definition = new { trigger = "WorkCreated", condition = new { }, action } });
            Assert.Equal(["definition.action"], half.Fields);
        }

        var status = await Admin.PostAsync(Rules, new
        {
            name = "R",
            definition = new { trigger = "WorkCreated", condition = new { status = "Closed" }, action = Tell("Planner") },
        });
        Assert.Equal(["definition.condition.status"], status.Fields);
        await CreateAsync("First", Assign(tech.Member));
        Assert.Equal(
            (HttpStatusCode.Conflict, "automation.name_taken"),
            (await Admin.PostAsync(Rules, new { name = "First", definition = Assign(tech.Member) })).Refusal);
    }

    [Fact]
    public async Task OnlyAnAdministratorOfTheOrganizationSeesTheRules()
    {
        var rule = await CreateAsync("First", Assign(tech.Member));
        var planner = await SignInAsync("planner", Role.FacilityAdmin);
        foreach (var path in new[] { "", $"/{rule}", $"/{rule}/versions", $"/{rule}/runs" })
        {
            Assert.Equal((path, Forbidden), (path, (await planner.Client.GetAsync($"{Rules}{path}")).Refusal));
        }

        Assert.Equal(
            Forbidden, (await planner.Client.PostAsync($"{Rules}/simulate", new { definition = Assign(tech.Member) })).Refusal);
        Assert.Equal(Forbidden, (await planner.Client.PostAsync($"{Rules}/{rule}/publish", new { version = 1 })).Refusal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"{Rules}/{Guid.NewGuid()}")).Refusal);
    }

    private static (string?, string?) Of(JsonElement run) => (TextOf(run, "outcome"), TextOf(run, "code"));

    private static object Assign(Guid person, string trigger = "WorkCreated") => new
    {
        trigger,
        condition = new { },
        action = new { kind = "Assign", target = new { assigneeId = person } },
    };

    private static object Tell(params string[] recipients) => new { kind = "Notify", recipients };

    private static object Notify(string recipient) =>
        new { trigger = "WorkCreated", condition = new { }, action = Tell(recipient) };

    private object FollowUp(string title) => new
    {
        trigger = "WorkCreated",
        condition = new { },
        action = new
        {
            kind = "FollowUp",
            followUp = new { title, description = "Look once more.", workTypeId = WorkType, priority = "Low" },
        },
    };

    private async Task<Guid> CreateAsync(string name, object definition)
    {
        var created = await Admin.PostAsync(Rules, new { name, definition });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Id;
    }

    private async Task<Guid> PublishAsync(object definition, string name = "First")
    {
        var rule = await CreateAsync(name, definition);
        var published = await Admin.PostAsync($"{Rules}/{rule}/publish", new { version = 1 });
        Assert.True(published.Status == HttpStatusCode.OK, $"{published.Status} {published.Body}");
        return rule;
    }

    private async Task<IReadOnlyList<JsonElement>> RunsAsync(Guid rule) => ItemsOf(await Admin.ReadAsync($"{Rules}/{rule}/runs"));

    private async Task<IEnumerable<string>> VersionsAsync(Guid rule) =>
        (await Admin.ReadAsync($"{Rules}/{rule}/versions")).EnumerateArray().Select(row =>
            $"{row.GetProperty("number")} {TextOf(row, "name")} "
            + row.GetProperty("definition").GetProperty("action").GetProperty("kind").GetString());

    private async Task<string> StatusAsync(Guid work) =>
        (string)(await Organization.ExecuteAsync("SELECT status FROM org.work_orders WHERE id = $1", work))!;

    private async Task<int> CountWorkAsync() => (int)(await Organization.ExecuteAsync(
        "SELECT count(*)::int FROM org.work_orders WHERE tenant_id = $1", Organization.Id))!;

    private async Task<int> CountEventsAsync() => (int)(await Organization.ExecuteAsync(
        "SELECT count(*)::int FROM platform.outbox WHERE tenant_id = $1 AND type = $2", Organization.Id, Raised))!;

    /// <summary>What a trial could leave behind.</summary>
    private async Task<string> FootprintAsync() => (string)(await Organization.ExecuteAsync(
        "SELECT concat_ws(' ', (SELECT sum(version) FROM org.work_orders WHERE tenant_id = $1), "
        + "(SELECT count(*) FROM org.work_orders WHERE tenant_id = $1), "
        + "(SELECT count(*) FROM platform.outbox WHERE tenant_id = $1), "
        + "(SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1), "
        + "(SELECT count(*) FROM org.notifications WHERE tenant_id = $1), "
        + "(SELECT count(*) FROM org.rule_runs WHERE tenant_id = $1))", Organization.Id))!;

    private async Task DeliverAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }

        Assert.Equal(0, await Organization.ExecuteAsync(
            "SELECT count(*)::int FROM platform.outbox WHERE tenant_id = $1 AND processed_at IS NULL", Organization.Id));
    }

    /// <summary>Hands the event to its consumer without the mark that it was delivered.</summary>
    private async Task HandAgainAsync()
    {
        await using var worker = CreateWorker();
        await using var scope = worker.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var consumer = Assert.Single(
            scope.ServiceProvider.GetServices<IOutboxConsumer>(), candidate => candidate.EventType == Raised);
        await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(Organization.Id, null), async token =>
            {
                var message = await context.Outbox.AsNoTracking().SingleAsync(row => row.Type == Raised, token);
                await consumer.HandleAsync(message, token);
                return await context.SaveChangesAsync(token);
            }, Token);
    }

    private ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddOutboxProcessing()
        .BuildServiceProvider(validateScopes: true);
}
