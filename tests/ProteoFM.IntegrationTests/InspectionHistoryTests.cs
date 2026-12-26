using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class InspectionHistoryTests(DatabaseFixture database) : InspectionRoundTestBase(database)
{
    private const string History = "reports/inspections/weekly";

    /// <summary>The Monday of the week before the present one. Noon on its Wednesday is in that week in every zone.</summary>
    private DateOnly LastMonday => Today.AddDays(-((((int)Today.DayOfWeek + 6) % 7) + 7));

    private DateTimeOffset Wednesday => At(LastMonday.AddDays(2), 12 * Hour);

    /// <summary>One round with 100 and 0, one that nobody began, and one inspection alone.</summary>
    [Fact]
    public async Task AWeekCountsByFacilityTeamAndProgram()
    {
        var team = await CreateTeamAsync(Technician.Member);
        var procedure = await WeighedAsync();
        var program = (await AddProgramAsync(Changed(
            Daily(Stop(procedure), Stop(procedure), Stop(procedure)), ("teamId", team)))).Id;
        var done = await StartAsync(program);
        await InspectAsync(done, 0, isDry: true);
        await SettleAsync(Walker, done, 1, "NotApplicable");
        await InspectAsync(done, 2, isDry: false);
        await MoveAsync(done, Wednesday, isBegun: true);
        await MoveAsync(await StartAsync(program), Wednesday.AddDays(1), isBegun: false);
        var alone = await OwnAsync(procedure);
        await AnswerAsync(Walker, alone, Seal, 0, YesNo(Seal, true));
        await StepAsync(Walker, alone, "submit");
        await SetDueAsync(alone, Wednesday);

        var facility = Assert.Single(await LastWeekAsync("Facility"));
        var week = facility.GetProperty("weeks")[0];
        AssertCounts(week, "rounds", planned: 2, done: 1, late: 0, missed: 1, nonconforming: 1, score: 50m);
        // Two of the first round, three of the missed one, and the one that was handed in after its time.
        AssertCounts(week, "inspections", planned: 6, done: 3, late: 1, missed: 3, nonconforming: 1, score: 66.67m);

        var teams = await LastWeekAsync("Team");
        Assert.Equal([team, null], teams.Select(IdOrNull));
        AssertCounts(
            teams[0].GetProperty("weeks")[0], "inspections", planned: 5, done: 2, late: 0, missed: 3, nonconforming: 1,
            score: 50m);
        var programs = await LastWeekAsync("Program");
        Assert.Equal([program, null], programs.Select(IdOrNull));
        Assert.Equal("Morning round", TextOf(programs[0], "name"));
        Assert.Equal([program], (await LastWeekAsync("Program", $"&programId={program}")).Select(IdOrNull));
        Assert.Equal([team], (await LastWeekAsync("Team", $"&teamId={team}")).Select(IdOrNull));
        Assert.Empty(await LastWeekAsync("Facility", $"&facilityId={Guid.NewGuid()}"));
    }

    /// <summary>The inspection of work has the time and the team of the work, and no program.</summary>
    [Fact]
    public async Task AnInspectionOfWorkBelongsToTheWeekOfTheWork()
    {
        await OfWorkAsync(await WeighedAsync());
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET due_at = $2 WHERE tenant_id = $1", Organization.Id, Wednesday);

        var week = Assert.Single(await LastWeekAsync("Program")).GetProperty("weeks")[0];

        AssertCounts(week, "inspections", planned: 1, done: 0, late: 1, missed: 0, nonconforming: 0, score: null);
    }

    [Fact]
    public async Task TheSensitiveWorkOfOthersIsNotCounted()
    {
        var category = (await Admin.PostAsync("request-categories", new { name = "Private", priority = "High" })).Id;
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = await WeighedAsync(), number = 1 }), ("categoryId", category),
            ("assignment", new { assigneeId = Technician.Member }));
        await ActAsync(Technician.Client, work, "start");
        await BeginAsync(Technician.Client, new { workOrderId = work });
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET due_at = $2 WHERE tenant_id = $1", Organization.Id, Wednesday);
        Assert.Single(await LastWeekAsync("Facility"));

        Assert.Equal(
            HttpStatusCode.OK,
            (await MakeSensitiveAsync(category, await CreateTeamAsync(Technician.Member))).Status);

        Assert.Empty(await LastWeekAsync("Facility"));
    }

    /// <summary>Monday begins fourteen hours before it does in UTC.</summary>
    [Fact]
    public async Task AWeekBeginsOnMondayInTheZoneOfTheFacility()
    {
        var site = (await Admin.PostAsync(
            "locations", new { kind = "Facility", code = "FAR", name = "FAR", timeZone = "Pacific/Kiritimati" })).Id;
        await Organization.GrantAsync(Technician.Member, site, Role.Technician);
        var procedure = await WeighedAsync();
        var monday = LastMonday.AddDays(7);
        var midnight = At(monday, -14 * Hour);
        foreach (var due in new[] { midnight.AddSeconds(-1), midnight, midnight.AddDays(7).AddSeconds(-1) })
        {
            var inspection = await BeginAsync(Admin, Alone(procedure, Technician.Member, site));
            await SetDueAsync(inspection.Id, due);
        }

        var history = await Admin.ReadAsync($"{History}?from={Day(LastMonday)}&to={Day(monday)}&facilityId={site}");

        Assert.Equal(Day(LastMonday), TextOf(history, "from"));
        Assert.Equal(Day(monday.AddDays(6)), TextOf(history, "to"));
        var weeks = Assert.Single(history.GetProperty("groups").EnumerateArray()).GetProperty("weeks");
        Assert.Equal(
            [(Day(LastMonday), 1), (Day(monday), 2)],
            weeks.EnumerateArray().Select(week =>
                (TextOf(week, "weekOn")!, week.GetProperty("inspections").GetProperty("planned").GetInt32())));
    }

    [Fact]
    public async Task AHistoryIsLimitedToWeeksAndRights()
    {
        var first = LastMonday;
        var most = await Admin.GetAsync($"{History}?from={Day(first)}&to={Day(first.AddDays((53 * 7) - 1))}");
        var more = await Admin.GetAsync($"{History}?from={Day(first)}&to={Day(first.AddDays(53 * 7))}");
        var none = await Admin.GetAsync(History);

        Assert.Equal(HttpStatusCode.OK, most.Status);
        Assert.Equal(HttpStatusCode.BadRequest, more.Status);
        Assert.Equal(
            "inspection_history.weeks_range", more.Body.GetProperty("errors").GetProperty("to")[0].GetString());
        Assert.Equal(["from", "to"], none.Fields.Order());
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync(AddressOf("9"))).Status);
        Assert.Equal(Forbidden, (await Walker.GetAsync(AddressOf("Facility"))).Refusal);
    }

    /// <summary>A manager of one site sees nothing of the other one.</summary>
    [Fact]
    public async Task AReaderSeesOnlyTheOwnFacilities()
    {
        var site = await Admin.AddFacilityAsync("OTHER");
        var manager = await SignInAsync("manager", Role.Requester);
        await Organization.GrantAsync(manager.Member, site, Role.FacilityAdmin);
        await Organization.GrantAsync(Technician.Member, site, Role.Technician);
        var procedure = await WeighedAsync();
        await SetDueAsync(await OwnAsync(procedure), Wednesday);
        await SetDueAsync((await BeginAsync(Admin, Alone(procedure, Technician.Member, site))).Id, Wednesday);

        var history = await manager.Client.ReadAsync(AddressOf("Facility"));

        Assert.Equal([site], history.GetProperty("groups").EnumerateArray().Select(IdOrNull));
    }

    private static string Day(DateOnly day) => day.ToString("O", null);

    private static Guid? IdOrNull(JsonElement group) =>
        group.GetProperty("id").ValueKind == JsonValueKind.Null ? null : IdOf(group);

    private static void AssertCounts(
        JsonElement week, string kind, int planned, int done, int late, int missed, int nonconforming, decimal? score)
    {
        var counts = week.GetProperty(kind);
        Assert.Equal(
            (planned, done, late, missed, nonconforming),
            (counts.GetProperty("planned").GetInt32(), counts.GetProperty("done").GetInt32(),
                counts.GetProperty("late").GetInt32(), counts.GetProperty("missed").GetInt32(),
                counts.GetProperty("nonconforming").GetInt32()));
        var mean = counts.GetProperty("score");
        Assert.Equal(score, mean.ValueKind == JsonValueKind.Null ? null : mean.GetDecimal());
    }

    private string AddressOf(string by) => $"{History}?from={Day(LastMonday)}&to={Day(LastMonday)}&by={by}";

    private async Task<IReadOnlyList<JsonElement>> LastWeekAsync(string by, string more = "") =>
        [.. (await Admin.ReadAsync(AddressOf(by) + more)).GetProperty("groups").EnumerateArray()];

    private async Task<JsonElement> StartAsync(Guid program)
    {
        var started = await Walker.PostAsync($"{Programs}/{program}/rounds", new { });
        Assert.Equal(HttpStatusCode.Created, started.Status);
        return started.Body;
    }

    private Task<object?> SetDueAsync(Guid inspection, DateTimeOffset dueAt) =>
        Organization.ExecuteAsync("UPDATE org.inspections SET due_at = $2 WHERE id = $1", inspection, dueAt);

    /// <summary>Moves a round to a week that has passed, as if it had been walked in its hour or never.</summary>
    private Task<object?> MoveAsync(JsonElement round, DateTimeOffset startsAt, bool isBegun) => Organization.ExecuteAsync(
        """
        WITH moved AS (
            UPDATE org.inspection_rounds SET created_at = $2, starts_at = $2, due_at = $2 + interval '1 hour',
                started_at = CASE WHEN $3 THEN $2 END, finished_at = CASE WHEN $3 THEN $2 + interval '30 minutes' END,
                period_on = CASE WHEN $3 THEN NULL ELSE ($2 AT TIME ZONE 'UTC')::date END,
                created_by = CASE WHEN $3 THEN created_by END
            WHERE id = $1 RETURNING id)
        UPDATE org.inspections AS inspection
        SET created_at = $2, started_at = $2, due_at = $2 + interval '1 hour', handed_in_at = $2 + interval '30 minutes'
        FROM org.inspection_round_checkpoints AS checkpoint, moved
        WHERE checkpoint.round_id = moved.id AND inspection.round_checkpoint_id = checkpoint.id
        """,
        IdOf(round), startsAt, isBegun);
}
