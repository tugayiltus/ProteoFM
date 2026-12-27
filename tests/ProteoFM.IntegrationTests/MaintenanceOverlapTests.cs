using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Plans that need the same thing at the same time, and people and workers who act at the same moment.</summary>
[Collection(nameof(RunsAlone))]
public sealed class MaintenanceOverlapTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    [Fact]
    public async Task ASuspendedPlanBlocksNobodyAndComesBackOnlyWithoutAConflict()
    {
        var first = await PlanAsync(Daily());
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        Assert.Single(await WorkOfAsync(first));
        Assert.Equal(WrongState, (await StepAsync(first, "resume")).Refusal);
        await StepAsync(first, "suspend", "The pump is lent out.");
        Assert.Equal(WrongState, (await StepAsync(first, "suspend", "Again.")).Refusal);
        Assert.Equal(WrongState, (await MoveAsync(first, Today.AddDays(1), Today.AddDays(2), 0)).Refusal);
        var second = await PlanAsync(Daily());

        Assert.Equal(Conflict, (await StepAsync(first, "resume")).Refusal);
        await StepAsync(second, "suspend", "One is enough.");
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(first, "resume")).Status);
    }

    [Fact]
    public async Task OpenWorkOfASuspendedPlanStillNeedsItsTime()
    {
        var (first, _) = await PlanWithEarlyWorkAsync();
        await StepAsync(first, "suspend", "The pump is lent out.");
        var second = await DraftAsync(Daily());

        Assert.Equal(Conflict, (await StepAsync(second, "publish")).Refusal);
        var found = Assert.Single((await Planner.ReadAsync($"maintenance-plans/{second}/conflicts")).EnumerateArray());
        Assert.Equal(first, found.GetProperty("planId").GetGuid());
        Assert.Equal(At(Today.AddDays(1)), found.GetProperty("otherDueAt").GetDateTimeOffset());

        await ChangeAsync(second, Daily() with { StartsOn = Text(Today.AddDays(2)) });
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(second, "publish")).Status);
    }

    [Fact]
    public async Task APlanComesBackOnlyWhenItsOpenWorkFitsToo()
    {
        var other = (await SignInAsync("other", Role.Technician)).Member;
        var asset = await AddAssetAsync("P-2");
        var (first, work) = await PlanWithEarlyWorkAsync();
        await PlanAsync(OnlyTomorrow() with { AssigneeId = other }, asset);
        await StepAsync(first, "suspend", "The pump is lent out.");

        await GiveAsync(work, other);
        Assert.Equal(Conflict, (await StepAsync(first, "resume")).Refusal);
        await GiveAsync(work, Member);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(first, "resume")).Status);
    }

    [Fact]
    public async Task OpenWorkCountsWithItsPresentPersonAndEstimate()
    {
        var other = (await SignInAsync("other", Role.Technician)).Member;
        var assets = new[] { await AddAssetAsync("P-2"), await AddAssetAsync("P-3") };
        var (first, work) = await PlanWithEarlyWorkAsync();
        await GiveAsync(work, other);

        await PlanAsync(OnlyTomorrow(), assets[0]);
        var second = await DraftAsync(OnlyTomorrow() with { AssigneeId = other }, assets[1]);
        Assert.Equal(Conflict, (await StepAsync(second, "publish")).Refusal);
        var found = Assert.Single((await Planner.ReadAsync($"maintenance-plans/{second}/conflicts")).EnumerateArray());
        Assert.Equal((first, "Assignee"), (found.GetProperty("planId").GetGuid(), TextOf(found, "kind")));

        var later = OnlyTomorrow() with { AssigneeId = other, LocalMinute = Morning + 120 };
        await ChangeAsync(second, later);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET estimate_minutes = 180 WHERE id = $1", work);
        Assert.Equal(Conflict, (await StepAsync(second, "publish")).Refusal);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET estimate_minutes = 120 WHERE id = $1", work);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(second, "publish")).Status);

        await Organization.ExecuteAsync("UPDATE org.work_orders SET estimate_minutes = 30 WHERE id = $1", work);
        Assert.Equal(Conflict, (await MoveAsync(first, Today.AddDays(1), Today.AddDays(1), Morning + 91)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(first, Today.AddDays(1), Today.AddDays(1), Morning + 90)).Status);
    }

    [Fact]
    public async Task PlansThatStartInMoreThanAYearAreComparedToo()
    {
        var terms = Daily() with { StartsOn = Text(Today.AddDays(500)) };
        await PlanAsync(terms);

        Assert.Equal(Conflict, (await StepAsync(await DraftAsync(terms), "publish")).Refusal);
    }

    [Fact]
    public async Task WorkOfTheFormerSiteOfAnAssetIsMovedOnlyByItsPlanners()
    {
        var site = await Admin.AddFacilityAsync("NORTH");
        var north = await SignInAsync("north", Role.Planner);
        await Organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", north.Member);
        await Organization.GrantAsync(north.Member, site, Role.Planner);
        var (plan, _) = await PlanWithEarlyWorkAsync();
        await Organization.ExecuteAsync("UPDATE org.assets SET facility_id = $1 WHERE id = $2", site, Pump);
        var client = new OrganizationClient(await Api.SignInAsync(Organization, north.Email), Organization);
        var version = (await client.ReadAsync($"maintenance-plans/{plan}")).GetProperty("version").GetInt32();
        var period = Today.AddDays(1);

        var refused = await client.PostAsync(
            $"maintenance-plans/{plan}/occurrences/{Text(period)}/reschedule",
            new { version, dueOn = Text(period), localMinute = Noon, reason = "The hall is closed." });

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), refused.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(plan, period, period, Noon)).Status);
    }

    /// <summary>The answer is the one for a day without a period, so nobody learns that hidden work is there.</summary>
    [Fact]
    public async Task APeriodOfAHiddenWorkTypeIsNotThereForThePlanner()
    {
        var (plan, _) = await PlanWithEarlyWorkAsync();
        var limited = await SignInAsync("limited", Role.Planner);
        await Organization.ExecuteAsync(
            "INSERT INTO org.work_type_grants (tenant_id, membership_id, work_type_id, created_at) "
            + "SELECT tenant_id, $1, id, now() FROM org.work_types WHERE tenant_id = $2 AND key = 'calibration'",
            limited.Member, Organization.Id);

        // The first period has its work already, the second one is only promised.
        foreach (var period in new[] { Today.AddDays(1), Today.AddDays(3) })
        {
            var version = (await limited.Client.ReadAsync($"maintenance-plans/{plan}")).GetProperty("version").GetInt32();
            var refused = await limited.Client.PostAsync(
                $"maintenance-plans/{plan}/occurrences/{Text(period)}/reschedule",
                new { version, dueOn = Text(period), localMinute = Noon, reason = "The hall is closed." });

            Assert.Equal((HttpStatusCode.NotFound, "not_found"), refused.Refusal);
            Assert.Equal(HttpStatusCode.OK, (await MoveAsync(plan, period, period, Noon)).Status);
        }
    }

    /// <summary>Work can have another type than its plan. The conflict stays, but its plan has no name for this planner.</summary>
    [Fact]
    public async Task HiddenWorkStillNeedsItsTimeWithoutTheNameOfItsPlan()
    {
        var limited = await SignInAsync("limited", Role.Planner);
        await LimitToAsync(limited.Member, "corrective");
        var (first, work) = await PlanWithEarlyWorkAsync();
        await StepAsync(first, "suspend", "The pump is lent out.");
        var second = await DraftAsync(Daily());
        var client = new OrganizationClient(await Api.SignInAsync(Organization, limited.Email), Organization);
        var address = $"maintenance-plans/{second}/conflicts";
        var known = Assert.Single((await client.ReadAsync(address)).EnumerateArray());
        Assert.Equal(first, known.GetProperty("planId").GetGuid());

        await GiveTypeAsync(work, "calibration");

        var hidden = Assert.Single((await client.ReadAsync(address)).EnumerateArray());
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("planId").ValueKind);
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("title").ValueKind);
        var version = (await client.ReadAsync($"maintenance-plans/{second}")).GetProperty("version").GetInt32();
        Assert.Equal(Conflict, (await client.PostAsync($"maintenance-plans/{second}/publish", new { version })).Refusal);
        Assert.Equal(
            first, Assert.Single((await Planner.ReadAsync(address)).EnumerateArray()).GetProperty("planId").GetGuid());
    }

    /// <summary>The type of the work decides, not the one of its plan.</summary>
    [Fact]
    public async Task APlannerMovesAPeriodWhoseWorkTheyMaySee()
    {
        var limited = await SignInAsync("limited", Role.Planner);
        await LimitToAsync(limited.Member, "calibration");
        var (plan, work) = await PlanWithEarlyWorkAsync();
        await GiveTypeAsync(work, "calibration");
        var client = new OrganizationClient(await Api.SignInAsync(Organization, limited.Email), Organization);
        var period = Today.AddDays(1);
        var version = (await client.ReadAsync($"maintenance-plans/{plan}")).GetProperty("version").GetInt32();

        var moved = await client.PostAsync(
            $"maintenance-plans/{plan}/occurrences/{Text(period)}/reschedule",
            new { version, dueOn = Text(period), localMinute = Noon, reason = "The hall is closed." });

        Assert.Equal(HttpStatusCode.OK, moved.Status);
        Assert.Equal(
            At(period, Noon), (await Planner.ReadAsync($"work-orders/{work}")).GetProperty("dueAt").GetDateTimeOffset());
    }

    /// <summary>Both requests wait at the same point, so none can finish before the other one began.</summary>
    [Fact]
    public async Task TwoPeoplePublishOneOfTwoConflictingPlansAtTheSameMoment()
    {
        var first = await DraftAsync(Daily());
        var second = await DraftAsync(Daily());
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await RunAsync(blocker, "SELECT 1 FROM platform.tenants WHERE id = $1 FOR NO KEY UPDATE", Organization.Id);

        var requests = Task.WhenAll(PublishAsync(Planner, first), PublishAsync(Planner, second));
        await WaitForAsync(blocker, 2);
        await transaction.CommitAsync(Token);
        var answers = await requests;

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(Conflict, answers.Single(answer => answer.Status != HttpStatusCode.OK).Refusal);
    }

    [Fact]
    public async Task AMoveWaitsForTheWorkerAndTakesTheNewWorkAlong()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        await GoToAsync(At(first));

        var moved = await DuringTheSweepAsync(() => MoveAsync(plan, first, first.AddDays(3), Noon));

        Assert.Equal(HttpStatusCode.OK, moved.Status);
        var work = Assert.Single(await WorkOfAsync(plan));
        Assert.Equal(
            At(first.AddDays(3), Noon),
            (await Planner.ReadAsync($"work-orders/{work}")).GetProperty("dueAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task APublicationWaitsForTheWorkerAndCountsFromTheNextPeriod()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        await ChangeAsync(plan, Daily() with { Title = "Change the oil" });
        await GoToAsync(At(first));

        var published = await DuringTheSweepAsync(() => StepAsync(plan, "publish"));

        Assert.Equal(HttpStatusCode.OK, published.Status);
        Assert.Single(await WorkOfAsync(plan));
        var rows = await OccurrencesAsync(first, first.AddDays(1));
        Assert.Equal(["Grease the pump", "Change the oil"], rows.Select(row => TextOf(row, "title")));
    }

    /// <summary>The list reads the plan, then a worker records the period, then the list reads the records.</summary>
    [Fact]
    public async Task APeriodIsShownOnceWhileTheWorkerRecordsIt()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await RunAsync(blocker, "LOCK TABLE org.maintenance_occurrences IN ACCESS EXCLUSIVE MODE");

        var list = OccurrencesAsync(first, first.AddDays(1), $"&planId={plan}");
        await WaitForAsync(blocker);
        await RunAsync(
            blocker,
            """
            INSERT INTO org.maintenance_occurrences
                (id, tenant_id, plan_id, revision_id, period_on, first_due_at, due_at, state)
            SELECT gen_random_uuid(), tenant_id, plan_id, id, $2, $3, $3, 'Missed'
            FROM org.maintenance_plan_revisions WHERE plan_id = $1
            """, plan, first, At(first));
        await RunAsync(blocker, "UPDATE org.maintenance_plans SET last_on = $2 WHERE id = $1", plan, first);
        await transaction.CommitAsync(Token);

        Assert.Equal([Text(first), Text(first.AddDays(1))], (await list).Select(row => TextOf(row, "periodOn")));
    }

    [Fact]
    public async Task TheWorkNamesWhoeverPublishedThePlan()
    {
        var second = await SignInAsync("second", Role.Planner);
        var plan = await DraftAsync(Daily());
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(second.Client, plan)).Status);
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();

        var work = Assert.Single(await WorkOfAsync(plan));
        Assert.Equal(
            await Organization.ExecuteAsync("SELECT user_id FROM identity.memberships WHERE id = $1", second.Member),
            await Organization.ExecuteAsync("SELECT created_by FROM org.work_orders WHERE id = $1", work));
    }

    /// <summary>A plan for each day whose work of tomorrow is made already.</summary>
    private async Task<(Guid Plan, Guid Work)> PlanWithEarlyWorkAsync()
    {
        var plan = await PlanAsync(Daily() with { StartsOn = Text(Today.AddDays(2)), WarningDays = 1 });
        await GoToAsync(At(Today.AddDays(1), Noon));
        await SweepAsync();
        return (plan, Assert.Single(await WorkOfAsync(plan)));
    }

    private Terms OnlyTomorrow() => Daily() with { EndsOn = Text(Today.AddDays(1)) };

    private async Task GiveAsync(Guid work, Guid person)
    {
        var version = (await Planner.ReadAsync($"work-orders/{work}")).GetProperty("version").GetInt32();
        var given = await Planner.PutAsync(
            $"work-orders/{work}/assignment", new { version, assigneeId = person, teamId = (Guid?)null });
        Assert.Equal(HttpStatusCode.OK, given.Status);
    }

    /// <summary>Publishes the first draft without a read before it.</summary>
    private static Task<Answer> PublishAsync(OrganizationClient person, Guid plan) =>
        person.PostAsync($"maintenance-plans/{plan}/publish", new { version = 1 });

    /// <summary>Starts a request while a worker holds the plan, and lets both go on when the request waits too.</summary>
    private async Task<Answer> DuringTheSweepAsync(Func<Task<Answer>> request)
    {
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await HoldNumbersAsync(blocker);
        var sweep = SweepAsync();
        await WaitForAsync(blocker);
        var answer = request();
        await WaitForAsync(blocker, 2);
        await transaction.CommitAsync(Token);
        await sweep;
        return await answer;
    }

    private static async Task RunAsync(NpgsqlConnection connection, string sql, params object[] values)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        await command.ExecuteNonQueryAsync(Token);
    }
}
