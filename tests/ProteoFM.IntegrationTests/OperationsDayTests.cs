using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// One day of one organization: planned maintenance, a request, a round of inspections with a fault, and a late round of
/// cleaning, by the people who do it. It shows that the parts work together and that no figure counts something twice.
/// Runs alone, because the worker takes the events and rounds of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class OperationsDayTests(DatabaseFixture database, StorageFixture storage)
    : CleaningTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Findings = "findings";
    private const string Lockout = "Lockout";

    private static readonly Guid Reading = new("00000400-0000-0000-0000-000000000001");
    private static readonly Guid Pressure = new("00000400-0000-0000-0000-000000000002");
    private static readonly TimeSpan TenMinutes = TimeSpan.FromMinutes(10);

    private Person planner = null!;
    private Person mechanic = null!;
    private Person supervisor = null!;
    private Person requester = null!;
    private Guid category;
    private Guid pump;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        planner = await SignInAsync("plan", Role.Planner);
        mechanic = await SignInAsync("mech", Role.Technician);
        supervisor = await SignInAsync("chief", Role.FacilityAdmin);
        requester = await SignInAsync("guest", Role.Requester);
        category = Made(await Admin.PostAsync("request-categories", new { name = "Machines", priority = "High" }));
        var kind = Made(await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" }));
        pump = Made(await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = kind,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        }));

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync("UPDATE org.cleaning_rounds SET notice_at = NULL WHERE notice_at IS NOT NULL");
    }

    [Fact]
    public async Task ADayOfMaintenanceRequestsInspectionsAndCleaningEndsWithNothingOpen()
    {
        await RuleTheWorkAsync();
        var plan = await PlanAsync();
        var inspections = (await AddProgramAsync(Daily(new
        {
            assetId = pump,
            procedureId = await WeighedAsync(),
            assigneeId = Technician.Member,
        }))).Id;
        var cleaning = (await AddCleaningAsync()).Id;
        Assert.Equal((0, 0, 0, 0), await CountsAsync());

        await PassAsync(At(Today.AddDays(1)) - Api.Clock.GetUtcNow());
        await MaintainAsync();
        await SweepAsync();

        var planned = await DoPlannedWorkAsync(plan);
        await PassAsync(TenMinutes);
        var requested = await HandleRequestAsync();
        await PassAsync(TenMinutes);
        var corrective = await CorrectFaultAsync(inspections);
        await PassAsync(TenMinutes);
        var followUp = await CleanAsync(cleaning);

        await AssertNothingIsOpenAsync([planned, requested, corrective, followUp]);
        await AssertReportsAsync(inspections, planned, requested, corrective);
        await AssertNobodyIsToldTwiceAsync();
    }

    /// <summary>The plan makes its work, and the work is done with the conditions of its type.</summary>
    private async Task<Guid> DoPlannedWorkAsync(Guid plan)
    {
        await MaintainAsync();
        var work = Assert.Single((Guid[])(await Organization.ExecuteAsync(
            "SELECT array_agg(work_order_id) FROM org.maintenance_occurrences "
            + "WHERE plan_id = $1 AND work_order_id IS NOT NULL", plan))!);
        Assert.Equal((1, 0, 0, 0), await CountsAsync());
        Assert.Equal([work], await OpenWorkAsync(supervisor));

        Assert.Equal(Unmet("document_required"), (await TryAsync(Technician, work, "start")).Refusal);
        await ProveAsync(work, Reading, new { });
        await ActAsync(Technician.Client, work, "start");
        var early = await TryAsync(Technician, work, "submit", "Two strokes for each bearing.");
        Assert.Equal(Unmet("measurement_required"), early.Refusal);
        await ProveAsync(work, Pressure, new { value = 4, unit = "Bar" });
        await ActAsync(Technician.Client, work, "submit", version => new { version, solution = "Two strokes for each bearing." });
        await ActAsync(supervisor.Client, work, "close");
        var closedAt = Api.Clock.GetUtcNow();

        var calendar = ItemsOf(await planner.Client.ReadAsync(
            $"maintenance-occurrences?from={Today:O}&to={Today.AddDays(7):O}&planId={plan}"));
        Assert.Equal([("Done", work), ("Coming", (Guid?)null)], calendar.Select(row => (TextOf(row, "status"), IdIn(row, "workOrderId"))));
        var maintenance = await mechanic.Client.ReadAsync($"assets/{pump}/maintenance");
        Assert.Equal(closedAt, maintenance.GetProperty("lastDoneAt").GetDateTimeOffset());
        Assert.Equal(At(Today.AddDays(7)), maintenance.GetProperty("nextDueAt").GetDateTimeOffset());
        await DeliverAsync();
        await AssertToldAsync(planner, "Submitted", "workOrderId", work);
        await AssertToldAsync(Technician, "Closed", "workOrderId", work);
        await AssertActivityAsync(work, Technician);
        Assert.Equal((0, 0, 0, 1), await CountsAsync());
        return work;
    }

    /// <summary>A request waits, is approved for the mechanic, is worked on and closed.</summary>
    private async Task<Guid> HandleRequestAsync()
    {
        var work = Made(await requester.Client.PostAsync("requests", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category,
            assetId = pump,
            title = "The pump is loud",
            description = "It hums since this morning.",
        }));
        Assert.Equal((0, 0, 1, 1), await CountsAsync());
        Assert.Equal("Waiting", await RequestStatusAsync(work));

        await ActAsync(planner.Client, work, "approve", version => new
        {
            version,
            workTypeId = WorkType,
            priority = "Medium",
            assignment = new { assigneeId = mechanic.Member },
        });
        Assert.Equal((1, 0, 0, 1), await CountsAsync());
        Assert.Contains(work, await OpenWorkAsync(mechanic));
        await DoAsync(mechanic, work, "The bracket is tight again.");

        await DeliverAsync();
        await AssertToldAsync(mechanic, "Assigned", "workOrderId", work);
        await AssertToldAsync(planner, "Submitted", "workOrderId", work);
        await AssertToldAsync(mechanic, "Closed", "workOrderId", work);
        await AssertToldAsync(requester, "RequestApproved", "workOrderId", work);
        Assert.Equal("Done", await RequestStatusAsync(work));
        await AssertActivityAsync(work, mechanic);
        Assert.Equal((0, 0, 0, 2), await CountsAsync());
        return work;
    }

    /// <summary>The round finds a fault. Its work is done, it is corrected, and somebody without a part in it verifies it.</summary>
    private async Task<Guid> CorrectFaultAsync(Guid program)
    {
        var round = await RoundAsync(Assert.Single(await RoundsOfAsync(program)));
        await InspectAsync(round, 0, isDry: false);
        var found = Assert.Single(ItemsOf(await planner.Client.ReadAsync($"{Findings}?programId={program}")));
        var (finding, inspection) = (IdOf(found), IdIn(found, "inspectionId"));
        var work = WorkOf(found);
        Assert.Equal((1, 1, 0, 2), await CountsAsync());
        Assert.False(await ConformsAsync(inspection));

        await AssignFindingAsync(finding, "Critical");

        // Nobody hears of a finding once its correction was handed over, so the message goes out now.
        await DeliverAsync();
        await AssertToldAsync(mechanic, "FindingAssigned", "findingId", finding);
        await GiveAsync(work, mechanic);
        Assert.Equal((HttpStatusCode.Conflict, "finding.order_open"), (await TryCorrectAsync(finding)).Refusal);
        await DoAsync(mechanic, work, "New seal.");
        await CorrectAsync(finding);
        Assert.Equal(Forbidden, (await TryVerifyAsync(mechanic, finding)).Refusal);
        Assert.False(await ConformsAsync(inspection));
        await VerifyAsync(finding);

        Assert.True(await ConformsAsync(inspection));
        await DeliverAsync();
        await AssertToldAsync(planner, "Submitted", "workOrderId", work);
        await AssertActivityAsync(work, mechanic);
        Assert.Equal((0, 0, 0, 3), await CountsAsync());
        return work;
    }

    /// <summary>
    /// A round of cleaning is late and reports a problem, a place is left out, and the supervisor sends one back. The problem
    /// is reported twice and stays one work.
    /// </summary>
    private async Task<Guid> CleanAsync(Guid program)
    {
        var round = await CleaningAsync(IdOf(Assert.Single(
            ItemsOf(await planner.Client.ReadAsync($"{CleaningRounds}?programId={program}")))));
        await CleanAsync(round, 0, isClean: false);
        await PassAsync(At(Today, Morning + Hour + 1) - Api.Clock.GetUtcNow());
        await RemindAsync();
        await RemindAsync();
        Assert.Equal("Late", StateOf(await CleaningAsync(round)));

        var leftOut = await LeaveOutAsync(Walker, round, 1);
        Assert.True(leftOut.Status == HttpStatusCode.OK, $"leave-out: {leftOut.Status} {leftOut.Body}");
        await CleanAsync(round, 2);
        var ended = await CleaningAsync(round);
        Assert.Equal("Incomplete", StateOf(ended));
        var work = IdIn(StopsOf(ended)[0], "followUpWorkOrderId")!.Value;
        Assert.Equal((1, 1, 0, 3), await CountsAsync());

        var sentBack = await CheckAsync(supervisor.Client, round, "CleanAgain", "Stains.", IdOf(StopOf(round, 0)));
        Assert.True(sentBack.Status == HttpStatusCode.OK, $"check: {sentBack.Status} {sentBack.Body}");
        var makeUp = await CleaningAsync(IdIn(sentBack.Body, "makeUpRoundId")!.Value);
        var again = await CleaningAsync(IdIn(sentBack.Body, "againRoundId")!.Value);
        await CleanAsync(makeUp, 0);
        await CleanAsync(again, 0, isClean: false);
        Assert.Equal(work, IdIn(StopsOf(await CleaningAsync(again))[0], "followUpWorkOrderId"));
        Assert.Equal((1, 1, 0, 3), await CountsAsync());
        Assert.Equal(2, await Organization.ExecuteAsync(
            "SELECT reports FROM org.cleaning_follow_ups WHERE tenant_id = $1", Organization.Id));
        foreach (var later in new[] { makeUp, again })
        {
            Assert.Equal(HttpStatusCode.OK, (await CheckAsync(supervisor.Client, later)).Status);
            Assert.Equal("Accepted", StateOf(await CleaningAsync(later)));
        }

        await GiveAsync(work, mechanic);
        await DoAsync(mechanic, work, "The drain is free again.");
        var reported = ItemsOf(await planner.Client.ReadAsync($"{Findings}?programId={program}"));
        Assert.Equal(2, reported.Count);
        foreach (var finding in reported.Select(IdOf))
        {
            await AssignFindingAsync(finding, "High");
            await CorrectAsync(finding);
            await VerifyAsync(finding);
        }

        await DeliverAsync();
        await AssertToldAsync(planner, "CleaningRoundLate", "cleaningRoundId", IdOf(round));
        await AssertToldAsync(Technician, "CleaningRoundLate", "cleaningRoundId", IdOf(round));
        await AssertToldAsync(planner, "CleaningPlaceLeftOut", "cleaningRoundId", IdOf(round));
        await AssertToldAsync(planner, "Submitted", "workOrderId", work);
        await AssertActivityAsync(work, mechanic);
        return work;
    }

    private async Task AssertNothingIsOpenAsync(IReadOnlyList<Guid> works)
    {
        Assert.Equal((0, 0, 0, 4), await CountsAsync());
        Assert.Empty(await OpenWorkAsync(planner));
        var findings = ItemsOf(await planner.Client.ReadAsync($"{Findings}?pageSize=100"));
        Assert.Equal(["Closed", "Closed", "Closed"], findings.Select(row => TextOf(row, "state")));

        var report = await supervisor.Client.ReadAsync("reports/work-orders?pageSize=100");
        var totals = report.GetProperty("totals");
        Assert.Equal(
            (4, 0, 0, 4, 0),
            (NumberOf(totals, "total"), NumberOf(totals, "open"), NumberOf(totals, "overdue"),
                NumberOf(totals, "completed"), NumberOf(totals, "cancelled")));
        var rows = ItemsOf(report.GetProperty("rows"));
        Assert.Equal(works.Order(), rows.Select(IdOf).Order());
        Assert.Equal(4, rows.Select(row => TextOf(row, "number")).Distinct().Count());
        Assert.All(rows, row => Assert.Equal("Closed", TextOf(row, "status")));
    }

    /// <summary>What the reports say about the pump and the zone after the day.</summary>
    private async Task AssertReportsAsync(Guid inspections, params Guid[] worksOfPump)
    {
        var history = ItemsOf(await planner.Client.ReadAsync($"assets/{pump}/history?pageSize=100"));
        Assert.Equal(worksOfPump.Length, history.Count(row => TextOf(row, "action") == "asset.work_closed"));
        var maintenance = (await planner.Client.ReadAsync($"assets/{pump}/reliability?from={Today:O}&to={Today:O}"))
            .GetProperty("figures").GetProperty("maintenance");
        Assert.Equal((1, 1), (NumberOf(maintenance, "due"), NumberOf(maintenance, "done")));

        var weekly = await supervisor.Client.ReadAsync(
            $"reports/inspections/weekly?from={Today:O}&to={Today:O}&by=Program");
        var walked = Assert.Single(weekly.GetProperty("groups").EnumerateArray());
        Assert.Equal(inspections, IdIn(walked, "id"));
        var week = Assert.Single(walked.GetProperty("weeks").EnumerateArray());
        foreach (var counts in new[] { week.GetProperty("rounds"), week.GetProperty("inspections") })
        {
            Assert.Equal(
                (1, 1, 0, 0, 1),
                (NumberOf(counts, "planned"), NumberOf(counts, "done"), NumberOf(counts, "late"),
                    NumberOf(counts, "missed"), NumberOf(counts, "nonconforming")));
        }

        // One round of three places. What was made up for and cleaned again does not count as planned.
        var zone = Assert.Single((await supervisor.Client.ReadAsync("reports/cleaning")).EnumerateArray());
        Assert.Equal(
            (1, 0, 3, 2, 1, 1),
            (NumberOf(zone, "rounds"), NumberOf(zone, "completeRounds"), NumberOf(zone, "planned"), NumberOf(zone, "done"),
                NumberOf(zone, "madeUp"), NumberOf(zone, "cleanedAgain")));
    }

    private async Task AssertNobodyIsToldTwiceAsync()
    {
        await MaintainAsync();
        await SweepAsync();
        await RemindAsync();
        await DeliverAsync();

        // No mail server runs here, so only the mails about the notices still wait.
        Assert.Equal("", await Organization.ExecuteAsync(
            "SELECT coalesce(string_agg(DISTINCT type, ', '), '') FROM platform.outbox "
            + "WHERE tenant_id = $1 AND processed_at IS NULL AND type <> 'notification.mail_requested'", Organization.Id));
        foreach (var person in new[] { planner, Technician, mechanic, supervisor, requester })
        {
            var told = (await NoticesAsync(person)).Select(row => (
                TextOf(row, "kind"), IdIn(row, "workOrderId"), IdIn(row, "findingId"), IdIn(row, "cleaningRoundId"))).ToList();
            Assert.Equal(told.Distinct(), told);
        }

        Assert.Equal(["RequestApproved"], (await NoticesAsync(requester)).Select(row => TextOf(row, "kind")));
        Assert.Equal((0, 0, 0, 4), await CountsAsync());
    }

    /// <summary>
    /// Planned work begins after the lockout was read and ends with a measurement. Each fault of an inspection makes work.
    /// </summary>
    private async Task RuleTheWorkAsync()
    {
        var rules = $"work-types/{await PreventiveAsync()}/field-rules";
        Done(await Admin.PutAsync($"{rules}/draft", new
        {
            version = NumberOf(await Admin.ReadAsync(rules), "version"),
            conditions = new object[]
            {
                new { id = Reading, stage = "Start", kind = "DocumentRead", subject = Lockout },
                new
                {
                    id = Pressure,
                    stage = "HandIn",
                    kind = "FinalMeasurement",
                    subject = "Pump",
                    quantity = "Pressure",
                    unit = "Bar",
                    least = 1,
                    most = 6,
                },
            },
        }));
        Done(await Admin.PostAsync($"{rules}/publish", new { version = NumberOf(await Admin.ReadAsync(rules), "version") }));
        Done(await Admin.PutAsync("finding-rule", new { version = 0, automaticWork = "EveryFailure" }));
    }

    /// <summary>Every week at 06:00 UTC from tomorrow, by the technician.</summary>
    private async Task<Guid> PlanAsync()
    {
        var plan = Made(await planner.Client.PostAsync("maintenance-plans", new
        {
            assetId = pump,
            terms = new
            {
                title = "Grease the pump",
                description = "Two strokes for each bearing.",
                workTypeId = await PreventiveAsync(),
                categoryId = category,
                priority = "High",
                estimateMinutes = 45,
                assigneeId = Technician.Member,
                teamId = (Guid?)null,
                departmentId = (Guid?)null,
                unit = "Week",
                every = 1,
                startsOn = Today.AddDays(1),
                endsOn = (DateOnly?)null,
                localMinute = Morning,
                timeZone = "UTC",
                months = Array.Empty<int>(),
                skippedDays = Array.Empty<DateOnly>(),
                warningDays = 0,
                procedureId = (Guid?)null,
            },
        }));
        var version = NumberOf(await planner.Client.ReadAsync($"maintenance-plans/{plan}"), "version");
        Done(await planner.Client.PostAsync($"maintenance-plans/{plan}/publish", new { version, reason = (string?)null }));
        return plan;
    }

    private async Task<Guid> PreventiveAsync() => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'preventive'", Organization.Id))!;

    private async Task<Answer> TryAsync(Person person, Guid work, string step, string? solution = null) =>
        await person.Client.PostAsync(
            $"work-orders/{work}/{step}", new { version = NumberOf(await WorkAsync(work), "version"), solution });

    private async Task ProveAsync(Guid work, Guid condition, object proof) =>
        Done(await Technician.Client.PostAsync($"work-orders/{work}/field-conditions/{condition}/proof", proof));

    /// <summary>The person does the work, and the planner closes it.</summary>
    private async Task DoAsync(Person person, Guid work, string solution)
    {
        await ActAsync(person.Client, work, "start");
        await ActAsync(person.Client, work, "submit", version => new { version, solution });
        await ActAsync(planner.Client, work, "close");
    }

    private async Task GiveAsync(Guid work, Person person) => Done(await planner.Client.PutAsync(
        $"work-orders/{work}/assignment",
        new { version = NumberOf(await WorkAsync(work), "version"), assigneeId = person.Member, teamId = (Guid?)null }));

    private async Task AssignFindingAsync(Guid finding, string severity) =>
        Done(await planner.Client.PostAsync($"{Findings}/{finding}/assign", new
        {
            version = await FindingVersionAsync(finding),
            severity,
            responsibleId = mechanic.Member,
            dueAt = Api.Clock.GetUtcNow().AddDays(3),
        }));

    private async Task<Answer> TryCorrectAsync(Guid finding) =>
        await mechanic.Client.PostAsync($"{Findings}/{finding}/correct", new
        {
            version = await FindingVersionAsync(finding),
            rootCause = "It was old.",
            correction = "It is new.",
            prevention = "Change it every year.",
        });

    private async Task CorrectAsync(Guid finding) => Done(await TryCorrectAsync(finding));

    private async Task<Answer> TryVerifyAsync(Person person, Guid finding) => await person.Client.PostAsync(
        $"{Findings}/{finding}/verify",
        new { version = await FindingVersionAsync(finding), passed = true, reason = "Looked at it." });

    private async Task VerifyAsync(Guid finding)
    {
        Done(await TryVerifyAsync(supervisor, finding));
        Assert.Equal("Closed", TextOf(ItemOf(await planner.Client.ReadAsync($"{Findings}/{finding}")), "state"));
    }

    private async Task<int> FindingVersionAsync(Guid finding) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.findings WHERE id = $1", finding))!;

    private async Task<bool> ConformsAsync(Guid? inspection) =>
        ItemOf(await supervisor.Client.ReadAsync($"{Inspections}/{inspection}")).GetProperty("isConforming").GetBoolean();

    private async Task<string?> RequestStatusAsync(Guid request) =>
        TextOf(await requester.Client.ReadAsync($"requests/mine/{request}"), "status");

    /// <summary>What the planner sees first: open, without a person, waiting for approval and completed.</summary>
    private async Task<(int Open, int Unassigned, int Waiting, int Completed)> CountsAsync()
    {
        var counts = await planner.Client.ReadAsync("work-orders/summary");
        return (NumberOf(counts, "open"), NumberOf(counts, "unassigned"), NumberOf(counts, "waitingForApproval"),
            NumberOf(counts, "completed"));
    }

    private static async Task<IEnumerable<Guid>> OpenWorkAsync(Person person) =>
        ItemsOf(await person.Client.ReadAsync("work-orders?measure=Open")).Select(IdOf);

    private static async Task<IReadOnlyList<JsonElement>> NoticesAsync(Person person) =>
        ItemsOf(await person.Client.ReadAsync("notifications?pageSize=100"));

    /// <summary>The person was told of it, and only once.</summary>
    private static async Task AssertToldAsync(Person person, string kind, string field, Guid id) => Assert.Single(
        await NoticesAsync(person), row => TextOf(row, "kind") == kind && IdIn(row, field) == id);

    /// <summary>The supervisor reads once that the work was handed in, with the name of the person, and once that it closed.</summary>
    private async Task AssertActivityAsync(Guid work, Person worker)
    {
        var events = ItemsOf(await supervisor.Client.ReadAsync("activities?pageSize=100"))
            .Where(row => IdIn(row, "subjectId") == work).ToList();
        var handedIn = Assert.Single(events, row => TextOf(row, "action") == "work_order.submitted");
        Assert.Equal(worker.Email, TextOf(handedIn, "actorName"));
        Assert.Single(events, row => TextOf(row, "action") == "work_order.closed");
    }

    /// <summary>Lets time pass. The people stay signed in, because this test is not about sessions.</summary>
    private async Task PassAsync(TimeSpan duration)
    {
        Api.Clock.Advance(duration);
        await Organization.ExecuteAsync(
            "UPDATE identity.sessions SET last_seen_at = $2, expires_at = $3 WHERE tenant_id = $1", Organization.Id,
            Api.Clock.GetUtcNow(), Api.Clock.GetUtcNow().AddHours(1));
    }

    private Task MaintainAsync() =>
        RunAsync(worker => worker.GetRequiredService<MaintenanceSweep>().RunAsync(Token), "could not be made");

    private Task RemindAsync() =>
        RunAsync(worker => worker.GetRequiredService<CleaningDelaySweep>().RunAsync(Token), "could not be sent");

    private Task DeliverAsync() => RunAsync(
        async worker =>
        {
            while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
            {
            }
        },
        "could not be sent");

    private async Task RunAsync(Func<IServiceProvider, Task> run, string failure)
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await run(worker);
        Assert.DoesNotContain(logs.Lines, line => line.Contains(failure, StringComparison.Ordinal));
    }

    private static (HttpStatusCode, string) Unmet(string code) =>
        (HttpStatusCode.UnprocessableEntity, $"field_rule.{code}");

    private static Guid WorkOf(JsonElement finding) =>
        finding.GetProperty("correctiveWork").GetProperty("details").GetProperty("workOrderId").GetGuid();

    private static Guid? IdIn(JsonElement row, string field)
    {
        var id = row.GetProperty(field);
        return id.ValueKind == JsonValueKind.Null ? null : id.GetGuid();
    }

    private static int NumberOf(JsonElement row, string field) => row.GetProperty(field).GetInt32();

    private static Guid Made(Answer answer)
    {
        Assert.True(answer.Status == HttpStatusCode.Created, $"{answer.Status} {answer.Body}");
        return answer.Id;
    }

    private static void Done(Answer answer) =>
        Assert.True(answer.Status == HttpStatusCode.OK, $"{answer.Status} {answer.Body}");
}
