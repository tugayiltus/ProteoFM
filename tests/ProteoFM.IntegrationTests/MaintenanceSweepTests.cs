using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due plans of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class MaintenanceSweepTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private const int Noon = 720;

    [Fact]
    public async Task EachPeriodMakesOnePieceOfWorkWithTheTermsOfThePlan()
    {
        var plan = await PlanAsync(Daily());
        var day = Today.AddDays(1);
        await SweepAsync();
        Assert.Empty(await WorkOfAsync(plan));

        await GoToAsync(At(day));
        await SweepAsync();
        // Another worker starts later, as after a restart.
        await SweepAsync();

        var work = await Planner.ReadAsync($"work-orders/{Assert.Single(await WorkOfAsync(plan))}");
        Assert.Equal("Assigned", TextOf(work, "status"));
        Assert.Equal("Grease the pump", TextOf(work, "title"));
        Assert.Equal("High", TextOf(work, "priority"));
        Assert.Equal(Estimate, work.GetProperty("estimateMinutes").GetInt32());
        Assert.Equal(At(day), work.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(["Assigned"], await NoticesAsync());

        await GoToAsync(At(day.AddDays(1)));
        await SweepAsync();
        Assert.Equal(2, (await WorkOfAsync(plan)).Count);
    }

    [Fact]
    public async Task AWarningMakesTheWorkBeforeItsTarget()
    {
        var day = Today.AddDays(10);
        var plan = await PlanAsync(Daily() with { Unit = "Week", StartsOn = Text(day), WarningDays = 7 });

        await GoToAsync(At(day.AddDays(-7)).AddMinutes(-1));
        await SweepAsync();
        Assert.Empty(await WorkOfAsync(plan));

        await GoToAsync(At(day.AddDays(-7)));
        await SweepAsync();
        var work = await Planner.ReadAsync($"work-orders/{Assert.Single(await WorkOfAsync(plan))}");
        Assert.Equal(At(day), work.GetProperty("dueAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task TwoWorkersMakeOnePieceOfWorkForEachPeriod()
    {
        var plans = new List<Guid>();
        for (var number = 0; number < 12; number++)
        {
            plans.Add(await PlanAsync(Daily() with { LocalMinute = number * 60 }));
        }

        await GoToAsync(At(Today.AddDays(1), Noon));
        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();

        foreach (var plan in plans)
        {
            Assert.Single(await WorkOfAsync(plan));
        }
    }

    /// <summary>The first worker holds the plan and waits for a number. The second one goes past it.</summary>
    [Fact]
    public async Task ASecondWorkerLeavesAPlanThatTheFirstOneHolds()
    {
        var plan = await PlanAsync(Daily());
        await GoToAsync(At(Today.AddDays(1)));
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await HoldNumbersAsync(blocker);

        var first = SweepAsync();
        await WaitForWorkerAsync(blocker);
        await SweepAsync();
        Assert.False(first.IsCompleted);
        Assert.Empty(await WorkOfAsync(plan));
        await transaction.CommitAsync(Token);
        await first;
        await SweepAsync();

        Assert.Single(await WorkOfAsync(plan));
    }

    [Fact]
    public async Task ThirtyFirstOfJanuaryAndTheShortMonthAfterItGiveOnePieceOfWorkEach()
    {
        var january = new DateOnly(Today <= new DateOnly(Today.Year, 1, 30) ? Today.Year : Today.Year + 1, 1, 31);
        var plan = await PlanAsync(Daily() with { Unit = "Month", StartsOn = Text(january) });
        DateOnly[] days = [january, new DateOnly(january.Year, 3, 1).AddDays(-1), new DateOnly(january.Year, 3, 31)];

        foreach (var day in days)
        {
            await GoToAsync(At(day));
            await Task.WhenAll(SweepAsync(), SweepAsync());
        }

        await GoToAsync(At(new DateOnly(january.Year, 4, 1)));
        await SweepAsync();
        Assert.Equal(3, (await WorkOfAsync(plan)).Count);
        Assert.Equal(
            days.Select(Text), (await OccurrencesAsync(january, days[^1])).Select(row => TextOf(row, "periodOn")));
    }

    /// <summary>A weekly plan of one season. The preview and the worker give the same periods.</summary>
    [Fact]
    public async Task AfterTheSeasonThereIsNoNewWorkAndThePreviewSaysTheSame()
    {
        var start = new DateOnly(Today.Year, Today.Month, 1).AddMonths(1);
        var terms = Daily() with
        {
            Unit = "Week",
            StartsOn = Text(start),
            EndsOn = Text(start.AddMonths(6)),
            Months = [start.Month],
        };
        var preview = await Planner.PostAsync("maintenance-plans/preview", new { assetId = Pump, terms });
        var promised = preview.Body.GetProperty("periods").EnumerateArray()
            .Select(row => row.GetProperty("startsAt").GetDateTimeOffset()).ToList();
        Assert.InRange(promised.Count, 4, 5);
        var plan = await PlanAsync(terms);

        foreach (var time in promised)
        {
            await GoToAsync(time);
            await SweepAsync();
        }

        await GoToAsync(At(start.AddMonths(2)));
        await SweepAsync();

        Assert.Equal(promised.Count, (await WorkOfAsync(plan)).Count);
        var shown = await OccurrencesAsync(start, start.AddMonths(2));
        Assert.Equal(promised, shown.Select(row => row.GetProperty("dueAt").GetDateTimeOffset()));
        Assert.Equal("Finished", TextOf(await ReadPlanAsync(plan), "state"));
    }

    [Fact]
    public async Task AfterAStandstillTheMissedPeriodsAreShownAndOnlyTheLastOneIsMade()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);

        await GoToAsync(At(first.AddDays(4)).AddMinutes(1));
        Assert.All(await OccurrencesAsync(first, Today), row => Assert.Equal("Late", TextOf(row, "status")));
        await SweepAsync();

        Assert.Single(await WorkOfAsync(plan));
        var rows = await OccurrencesAsync(first, Today.AddDays(1));
        Assert.Equal(
            ["Missed", "Missed", "Missed", "Missed", "Late", "Coming"], rows.Select(row => TextOf(row, "status")));
        Assert.Equal(4, (await OccurrencesAsync(first, Today, "&status=Missed")).Count);
    }

    [Fact]
    public async Task ASuspendedPlanMakesNoWorkKeepsTheOpenWorkAndGoesOnLater()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        await GoToAsync(At(first));
        await SweepAsync();
        var suspended = await StepAsync(plan, "suspend", "The hall is rebuilt.");
        Assert.Equal(HttpStatusCode.OK, suspended.Status);
        Assert.Equal("Suspended", TextOf(suspended.Body, "state"));
        Assert.Equal("The hall is rebuilt.", TextOf(suspended.Body, "suspensionReason"));

        await GoToAsync(At(first.AddDays(2)));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        Assert.Equal("Assigned", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "status"));
        Assert.Equal(["Late", "Suspended", "Suspended", "Suspended"], await StatusesAsync(first, first.AddDays(3)));

        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "resume")).Status);
        await SweepAsync();
        Assert.Single(await WorkOfAsync(plan));
        Assert.Equal(["Late", "Suspended", "Suspended", "Coming"], await StatusesAsync(first, first.AddDays(3)));
        await GoToAsync(At(first.AddDays(3)));
        await SweepAsync();
        Assert.Equal(2, (await WorkOfAsync(plan)).Count);
    }

    [Fact]
    public async Task AnAssetOutOfUseSuspendsItsPlan()
    {
        var plan = await PlanAsync(Daily());
        await Organization.ExecuteAsync("UPDATE org.assets SET is_active = false WHERE id = $1", Pump);

        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();

        Assert.Empty(await WorkOfAsync(plan));
        var details = await ReadPlanAsync(plan);
        Assert.Equal("Suspended", TextOf(details, "state"));
        Assert.Equal(JsonValueKind.Null, details.GetProperty("suspendedBy").ValueKind);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), (await StepAsync(plan, "resume")).Refusal);
    }

    [Fact]
    public async Task AMovedPeriodKeepsItsFirstTargetAndDoesNotMoveTheLaterOnes()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(plan, first, first.AddDays(1), Noon)).Status);

        await GoToAsync(At(first));
        await SweepAsync();
        Assert.Empty(await WorkOfAsync(plan));
        await GoToAsync(At(first.AddDays(1)));
        await SweepAsync();
        Assert.Single(await WorkOfAsync(plan));
        await GoToAsync(At(first.AddDays(1), Noon));
        await SweepAsync();

        Assert.Equal(2, (await WorkOfAsync(plan)).Count);
        var rows = await OccurrencesAsync(first, first.AddDays(2));
        Assert.Equal(
            [Text(first.AddDays(1)), Text(first), Text(first.AddDays(2))], rows.Select(row => TextOf(row, "periodOn")));
        Assert.Equal(At(first), rows[1].GetProperty("firstDueAt").GetDateTimeOffset());
        Assert.Equal(At(first.AddDays(1), Noon), rows[1].GetProperty("dueAt").GetDateTimeOffset());
        Assert.True(rows[1].GetProperty("isFirstDueBroken").GetBoolean());
        Assert.Equal(At(first.AddDays(2)), rows[2].GetProperty("dueAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task MovingMadeWorkMovesItsTargetAndTellsTheTechnician()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        await GoToAsync(At(first));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));

        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(plan, first, first.AddDays(3), Noon)).Status);

        Assert.Equal(
            At(first.AddDays(3), Noon),
            (await Planner.ReadAsync($"work-orders/{work}")).GetProperty("dueAt").GetDateTimeOffset());
        Assert.Contains("Rescheduled", await NoticesAsync());
        var details = await Planner.ReadAsync($"maintenance-plans/{plan}/occurrences/{Text(first)}");
        var move = Assert.Single(details.GetProperty("moves").EnumerateArray());
        Assert.Equal(At(first), move.GetProperty("fromDueAt").GetDateTimeOffset());
        Assert.Equal("The hall is closed.", TextOf(move, "reason"));
        Assert.NotNull(TextOf(move, "movedBy"));
        Assert.Equal(At(first), details.GetProperty("occurrence").GetProperty("firstDueAt").GetDateTimeOffset());

        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(work)).Status);
        Assert.Equal(WrongState, (await MoveAsync(plan, first, first.AddDays(4), Noon)).Refusal);
    }

    [Fact]
    public async Task AMissedPeriodCanGetANewDate()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        await GoToAsync(At(first.AddDays(1)));
        await SweepAsync();

        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(plan, first, Today, Noon)).Status);
        await GoToAsync(At(Today, Noon));
        await SweepAsync();

        Assert.Equal(2, (await WorkOfAsync(plan)).Count);
        var row = (await OccurrencesAsync(first, Today)).Single(one => TextOf(one, "periodOn") == Text(first));
        Assert.True(row.GetProperty("isFirstDueBroken").GetBoolean());
    }

    [Fact]
    public async Task AChangeCountsOnlyAfterItsPublication()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        var changed = await ChangeAsync(plan, Daily() with { Title = "Change the oil", LocalMinute = Noon });
        Assert.Equal(HttpStatusCode.OK, changed.Status);

        await GoToAsync(At(first));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        Assert.Equal("Grease the pump", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "title"));

        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "publish")).Status);
        await GoToAsync(At(first.AddDays(1), Noon));
        await SweepAsync();
        var works = await WorkOfAsync(plan);
        Assert.Equal(2, works.Count);
        Assert.Equal("Change the oil", TextOf(await Planner.ReadAsync($"work-orders/{works[1]}"), "title"));
        Assert.Equal(
            ["Grease the pump", "Change the oil"],
            (await OccurrencesAsync(first, first.AddDays(1))).Select(row => TextOf(row, "title")));
    }

    [Fact]
    public async Task TheAssetShowsItsLastAndItsNextMaintenance()
    {
        var plan = await PlanAsync(Daily());
        var first = Today.AddDays(1);
        var before = await Technician.ReadAsync($"assets/{Pump}/maintenance");
        Assert.Equal(JsonValueKind.Null, before.GetProperty("lastDoneAt").ValueKind);
        Assert.Equal(At(first), before.GetProperty("nextDueAt").GetDateTimeOffset());

        await GoToAsync(At(first));
        await SweepAsync();
        await GoToAsync(At(first).AddHours(1));
        var late = await Technician.ReadAsync($"assets/{Pump}/maintenance");
        Assert.Equal(At(first), late.GetProperty("nextDueAt").GetDateTimeOffset());
        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(Assert.Single(await WorkOfAsync(plan)))).Status);

        var after = await Technician.ReadAsync($"assets/{Pump}/maintenance");
        Assert.Equal(Api.Clock.GetUtcNow(), after.GetProperty("lastDoneAt").GetDateTimeOffset(), TimeSpan.FromSeconds(1));
        Assert.Equal(At(first.AddDays(1)), after.GetProperty("nextDueAt").GetDateTimeOffset());
        Assert.Equal(["Done"], await StatusesAsync(first, first));
    }

    private async Task<IEnumerable<string?>> StatusesAsync(DateOnly from, DateOnly to) =>
        (await OccurrencesAsync(from, to)).Select(row => TextOf(row, "status"));

    private async Task<IEnumerable<string?>> NoticesAsync() =>
        ItemsOf(await Technician.ReadAsync("notifications")).Select(row => TextOf(row, "kind"));

    private async Task<Answer> CloseAsync(Guid work)
    {
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "submit", version => new { version, solution = "Greased." });
        return await ActAsync(Planner, work, "close");
    }

    /// <summary>Whoever needs a number of this organization has to wait, also in a test around New Year.</summary>
    private async Task HoldNumbersAsync(Npgsql.NpgsqlConnection blocker)
    {
        await using var hold = new Npgsql.NpgsqlCommand(
            "INSERT INTO org.work_order_counters AS counter (tenant_id, year, last) "
            + "SELECT $1, year, 1 FROM generate_series($2, $2 + 2) AS year "
            + "ON CONFLICT (tenant_id, year) DO UPDATE SET last = counter.last", blocker);
        hold.Parameters.AddWithValue(Organization.Id);
        hold.Parameters.AddWithValue(Today.Year - 1);
        await hold.ExecuteNonQueryAsync(Token);
    }

    private static async Task WaitForWorkerAsync(Npgsql.NpgsqlConnection blocker)
    {
        await using var search = new Npgsql.NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM pg_stat_activity AS waiting "
            + "WHERE pg_backend_pid() = ANY(pg_blocking_pids(waiting.pid)))", blocker);
        // Inside a transaction the list of connections stays as it was first read, so a later connection would be missing.
        await using var forget = new Npgsql.NpgsqlCommand("SELECT pg_stat_clear_snapshot()", blocker);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!(bool)(await search.ExecuteScalarAsync(limit.Token))!)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);
            await forget.ExecuteNonQueryAsync(limit.Token);
        }
    }
}
