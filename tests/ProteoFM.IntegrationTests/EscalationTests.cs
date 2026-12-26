using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due work of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class EscalationTests(DatabaseFixture database) : SlaTestBase(database)
{
    private const string Rules = "escalation-rule-sets";

    private static readonly string[] Planner = ["Planner"];

    private static readonly string[] PlannersAndAdministrators = ["Planner", "FacilityAdmin", "OrgAdmin"];

    /// <summary>
    /// A level of 100 percent comes when the 60 minutes are used up. A level of 101 percent comes within the first exceeded
    /// minute, so there is none at the limit.
    /// </summary>
    [Theory]
    [InlineData(100, 59, false)]
    [InlineData(100, 60, true)]
    [InlineData(101, 60, false)]
    [InlineData(101, 61, true)]
    public async Task ALevelComesAtItsShareOfSixtyMinutes(int percent, int minutes, bool isTold)
    {
        await PublishAsync(resolution: 60);
        await PromiseAsync(percent);
        var id = await CreateAsync(Member);

        await AtAsync(Now.AddMinutes(minutes));

        Assert.Equal(isTold ? [1] : [], await LevelsAsync(id));
    }

    [Fact]
    public async Task ThreeLevelsFollowTheWorkingTimeAcrossAPauseAndAHoliday()
    {
        // The target is 48 hours of work, around the clock. The levels come after 24, 48 and 72 hours of it.
        var start = Now;
        var holiday = DateOnly.FromDateTime(start.AddHours(26).UtcDateTime).AddDays(1);
        var calendar = await Admin.PostAsync("sla/calendars", new
        {
            name = "Always",
            timeZone = "UTC",
            hours = Enum.GetNames<DayOfWeek>().Select(day => new { day, fromMinute = 0, toMinute = 1440 }),
            holidays = new[] { holiday },
        });
        await Admin.PostAsync($"sla/calendars/{calendar.Id}/publish", new { version = 1 });
        await PublishAsync(calendar.Id, resolution: 48 * 60);
        await PromiseAsync(50, 100, 150);
        var id = await CreateAsync(Member);
        await MoveAsync(Technician, id, "start", version => new { version });
        await MoveAsync(Technician, id, "hold", version => new { version, reason = "Parts" });
        await AtAsync(start.AddHours(2));
        await MoveAsync(Technician, id, "resume", version => new { version });

        // Two hours of waiting move everything. The holiday lies between the first level and the second.
        await AtAsync(start.AddHours(26).AddMinutes(-1));
        Assert.Empty(await LevelsAsync(id));
        await AtAsync(start.AddHours(26).AddSeconds(1));
        Assert.Equal([1], await LevelsAsync(id));
        await AtAsync(start.AddHours(74).AddMinutes(-1));
        Assert.Equal([1], await LevelsAsync(id));
        await AtAsync(start.AddHours(74).AddSeconds(1));
        Assert.Equal([1, 2], await LevelsAsync(id));
        await AtAsync(start.AddHours(98).AddMinutes(-1));
        Assert.Equal([1, 2], await LevelsAsync(id));
        await AtAsync(start.AddHours(98).AddSeconds(1));
        Assert.Equal([1, 2, 3], await LevelsAsync(id));
    }

    [Fact]
    public async Task AfterDaysWithoutAWorkerTwoOfThemRecordEachLevelOnce()
    {
        await PublishAsync();
        await PromiseAsync(50, 100, 150);
        var id = await CreateAsync();
        Api.Clock.Advance(TimeSpan.FromDays(3));

        // Read from the database: the sessions of the people ended during these days.
        const string ReadVersion = "SELECT version FROM org.work_orders WHERE id = $1";
        var version = await Organization.ExecuteAsync(ReadVersion, id);
        Assert.NotNull(version);

        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();

        Assert.Equal([1, 2, 3], await LevelsAsync(id));
        Assert.Equal(version, await Organization.ExecuteAsync(ReadVersion, id));
        Assert.Equal(3L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 AND action = 'work_order.escalated'", id));
    }

    /// <summary>Somebody changes the work at this moment. The worker leaves it alone and takes it the next time.</summary>
    [Fact]
    public async Task TheWorkerDoesNotWaitForWorkThatSomebodyHolds()
    {
        await PublishAsync();
        await PromiseAsync(50);
        var id = await CreateAsync();
        Api.Clock.Advance(TimeSpan.FromDays(3));
        await using var person = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await person.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand("SELECT 1 FROM org.work_orders WHERE id = $1 FOR UPDATE", person);
        hold.Parameters.AddWithValue(id);
        await hold.ExecuteNonQueryAsync(Token);

        await SweepAsync().WaitAsync(TimeSpan.FromSeconds(20), Token);
        Assert.Empty(await LevelsAsync(id));

        await transaction.CommitAsync(Token);
        await SweepAsync();
        Assert.Equal([1], await LevelsAsync(id));
    }

    [Theory]
    [InlineData("Postponed")]
    [InlineData("PendingReview")]
    [InlineData("Closed")]
    public async Task WorkThatNobodyHasToDoNowIsLeftAlone(string status)
    {
        await PublishAsync();
        await PromiseAsync(50);
        var id = await CreateAsync(Member);
        if (status == "Postponed")
        {
            var until = Now.AddDays(1);
            await MoveAsync(Admin, id, "postpone", version => new { version, until });
        }
        else
        {
            await DeliverAsync(id);
        }

        if (status == "Closed")
        {
            await MoveAsync(Admin, id, "close", version => new { version });
        }

        await AtAsync(Now.AddHours(3));

        Assert.Equal(status, (await ReadAsync(id)).GetProperty("status").GetString());
        Assert.Empty(await LevelsAsync(id));
    }

    [Fact]
    public async Task ReturnedWorkIsEscalatedForTheTimeOfTheReviewToo()
    {
        await PublishAsync();
        await PromiseAsync(50);
        var id = await CreateAsync(Member);
        await DeliverAsync(id);
        await AtAsync(Now.AddHours(3));
        await MoveAsync(Admin, id, "return", version => new { version, reason = "It still drips." });

        await SweepAsync();

        Assert.Equal([1], await LevelsAsync(id));
    }

    [Fact]
    public async Task ReopenedWorkBeginsAgainWithTheFirstLevel()
    {
        await PublishAsync();
        await PromiseAsync(50);
        var id = await CreateAsync(Member);
        await AtAsync(Now.AddHours(3));
        await DeliverAsync(id);
        await MoveAsync(Admin, id, "close", version => new { version });
        await MoveAsync(Admin, id, "reopen", version => new { version, reason = "It drips again." });
        await SweepAsync();
        Assert.Equal([1], await LevelsAsync(id));

        await AtAsync(Now.AddHours(3));

        Assert.Equal([1, 1], await LevelsAsync(id));
    }

    [Fact]
    public async Task ANewPriorityMovesTheLevelsThatAreStillToCome()
    {
        await PublishAsync();
        await PromiseAsync(50, 100);
        var id = await CreateAsync();
        var start = Now;
        await AtAsync(start.AddMinutes(121));
        Assert.Equal([1], await LevelsAsync(id));

        // The target of the high priority is 120 minutes and has passed. The first level is not repeated.
        await UpdateAsync(id, "High", null);
        await SweepAsync();

        Assert.Equal([1, 2], await LevelsAsync(id));
    }

    [Fact]
    public async Task TheRulesOfTheSiteGoFirstAndRunningWorkKeepsItsOwn()
    {
        await PublishAsync();
        await PromiseAsync(50);
        var early = await CreateAsync();
        var site = await Admin.PostAsync(Rules, RuleSet(Organization.FacilityId, 100, 200));
        Assert.Equal(HttpStatusCode.Created, site.Status);
        var late = await CreateAsync();

        await AtAsync(Now.AddMinutes(121));

        Assert.Equal([1], await LevelsAsync(early));
        Assert.Equal(Planner, await RecipientsAsync(early));
        Assert.Empty(await LevelsAsync(late));
    }

    [Fact]
    public async Task APersonEscalatesWithAReasonAndTheRightToPlan()
    {
        var id = await CreateAsync(Member);
        Assert.True((await ReadAsync(id)).GetProperty("canEscalate").GetBoolean());

        var silent = await MoveAsync(Admin, id, "escalate", version => new { version, reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, silent.Status);
        var refused = await MoveAsync(Technician, id, "escalate", version => new { version, reason = "Help." });
        Assert.Equal(HttpStatusCode.Forbidden, refused.Status);

        var done = await MoveAsync(Admin, id, "escalate", version => new { version, reason = " Water in the lift. " });

        Assert.Equal(HttpStatusCode.OK, done.Status);
        var row = Assert.Single(done.Body.GetProperty("escalations").EnumerateArray());
        Assert.Equal("Water in the lift.", row.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("level").ValueKind);
        Assert.Equal(PlannersAndAdministrators, await RecipientsAsync(id));

        await DeliverAsync(id);
        var review = await MoveAsync(Admin, id, "escalate", version => new { version, reason = "Late." });
        Assert.Equal((HttpStatusCode.Conflict, "work_order.wrong_status"), Of(review));
        Assert.False((await ReadAsync(id)).GetProperty("canEscalate").GetBoolean());
    }

    [Fact]
    public async Task RulesAreKeptOncePerScope()
    {
        var first = await Admin.PostAsync(Rules, RuleSet(null, 80, 100));
        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "escalation_rule_set.exists"), Of(await Admin.PostAsync(Rules, RuleSet(null, 50))));

        var levels = new[] { new { percent = 90, recipients = Planner } };
        var changed = await Admin.PutAsync($"{Rules}/{first.Id}", new { version = 1, levels });
        Assert.Equal(HttpStatusCode.OK, changed.Status);
        var row = Assert.Single((await Admin.ReadAsync(Rules)).GetProperty("items").EnumerateArray());
        Assert.Equal(90, Assert.Single(row.GetProperty("levels").EnumerateArray()).GetProperty("percent").GetInt32());
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            Of(await Admin.PutAsync($"{Rules}/{first.Id}", new { version = 1, levels })));

        Assert.Equal(HttpStatusCode.Conflict, (await Admin.DeleteAsync($"{Rules}/{first.Id}?version=1")).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Rules}/{first.Id}?version=2")).Status);
        Assert.Empty((await Admin.ReadAsync(Rules)).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await Technician.GetAsync(Rules)).Status);
    }

    [Theory]
    [InlineData] // no level
    [InlineData(50, 60, 70, 80)] // more than three
    [InlineData(100, 100)] // not rising
    [InlineData(0)]
    [InlineData(1001)]
    public async Task WrongLevelsAreRefused(params int[] percents)
    {
        var refused = await Admin.PostAsync(Rules, RuleSet(null, percents));
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
    }

    [Fact]
    public async Task ALevelNeedsSomebodyToTell()
    {
        var levels = new[] { new { percent = 50, recipients = Array.Empty<string>() } };
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.PostAsync(Rules, new { levels })).Status);
    }

    private static object RuleSet(Guid? facilityId, params int[] percents) =>
        new { facilityId, levels = percents.Select(percent => new { percent, recipients = Planner }) };

    private async Task PromiseAsync(params int[] percents) =>
        Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsync(Rules, RuleSet(null, percents))).Status);

    /// <summary>Lets the time pass until this moment, and the worker run once.</summary>
    private async Task AtAsync(DateTimeOffset moment)
    {
        Api.Clock.Advance(moment - Now);
        await SweepAsync();
    }

    /// <summary>The recipients of the only record.</summary>
    private async Task<string[]> RecipientsAsync(Guid id) => (string[])(await Organization.ExecuteAsync(
        "SELECT recipients FROM org.escalations WHERE work_order_id = $1", id))!;

    private async Task<List<int>> LevelsAsync(Guid id) => [.. (int[])(await Organization.ExecuteAsync(
        "SELECT coalesce(array_agg(level ORDER BY created_at, level), '{}') FROM org.escalations WHERE work_order_id = $1",
        id))!];
}
