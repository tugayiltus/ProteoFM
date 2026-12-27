using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The look at a leave shows the maintenance that is still to come. Runs alone, because a sweep takes the plans of
/// every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class LeaveMaintenanceTests(DatabaseFixture database) : PlanningTestBase(database)
{
    /// <summary>The longest leave.</summary>
    private const int YearOfDays = 366;

    /// <summary>How many coming periods one look reads.</summary>
    private const int MostPeriods = 2_000;

    [Fact]
    public async Task TheMaintenanceOfThePersonIsInTheLookUntilItIsWork()
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        await BookAsync(work, Member, At(Tomorrow, Eight));
        var plan = await PlanAsync(Daily() with { Every = 2, LocalMinute = Noon, WarningDays = 2 });
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        var before = await ReadImpactAsync(leave.Id);

        Assert.Equal((2, 2), TotalsOf(before));
        Assert.True(before.GetProperty("isComplete").GetBoolean());
        Assert.Equal(work, WorkOf(ConflictsOf(before)[0]));
        var coming = ConflictsOf(before)[1];
        Assert.Equal((plan, Text(Tomorrow)), PeriodOf(coming));
        Assert.Equal("Grease the pump", TextOf(coming.GetProperty("maintenance"), "title"));
        Assert.Equal(At(Tomorrow, Noon), coming.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(Member, coming.GetProperty("assigneeId").GetGuid());
        Assert.Equal(JsonValueKind.Null, coming.GetProperty("work").ValueKind);
        Assert.Equal(JsonValueKind.Null, coming.GetProperty("bookingId").ValueKind);

        // The same period is there once, as soon as it is work.
        await SweepAsync();
        var after = ConflictsOf(await ReadImpactAsync(leave.Id));

        Assert.Equal(2, after.Count);
        Assert.Equal((await WorkOfAsync(plan))[0], WorkOf(after[1]));
        Assert.Equal(JsonValueKind.Null, after[1].GetProperty("maintenance").ValueKind);
    }

    [Fact]
    public async Task OnlyThePeriodsInTheLeaveCountAndADeputyTakesTheirWeight()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var plan = await PlanAsync(Daily() with { LocalMinute = Noon });
        var leave = await AskForLeaveAsync(Technician, Tomorrow.AddDays(1), Tomorrow.AddDays(2));

        var impact = await ReadImpactAsync(leave.Id);

        Assert.Equal((2, 0), TotalsOf(impact));
        Assert.Equal(
            [(plan, Text(Tomorrow.AddDays(1))), (plan, Text(Tomorrow.AddDays(2)))], ConflictsOf(impact).Select(PeriodOf));
        Assert.All(ConflictsOf(impact), row => Assert.Equal([second.Member], DeputiesOf(row)));
    }

    [Fact]
    public async Task MaintenanceOfNobodyCountsOnlyWhenNobodyElseCouldDoIt()
    {
        var second = await SignInAsync("second", Role.Technician);
        await AddDayShiftAsync(Member, second.Member);
        var skill = await AddQualifiedSkillAsync();
        await QualifyAsync(Member, skill);
        var team = await CreateTeamAsync(Member, second.Member);
        var plan = await PlanAsync(Daily() with { AssigneeId = null, TeamId = team, LocalMinute = Noon });
        await PlanAsync(Daily() with { AssigneeId = second.Member, LocalMinute = Noon }, await AddAssetAsync("P-2"));
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        var alone = await ReadImpactAsync(leave.Id);

        Assert.Equal((1, 1), TotalsOf(alone));
        var conflict = Assert.Single(ConflictsOf(alone));
        Assert.Equal((plan, Text(Tomorrow)), PeriodOf(conflict));
        Assert.Equal(JsonValueKind.Null, conflict.GetProperty("assigneeId").ValueKind);

        await QualifyAsync(second.Member, skill);
        Assert.Equal((0, 0), TotalsOf(await ReadImpactAsync(leave.Id)));
    }

    /// <summary>The planner learns that the person is needed elsewhere, and not for what.</summary>
    [Fact]
    public async Task MaintenanceOfAnotherSiteIsATimeWithoutAName()
    {
        var other = await Admin.AddFacilityAsync("B2");
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE tenant_id = $1", Organization.Id);
        await Organization.GrantAsync(Member, other, Role.Technician);
        var asset = await AddAssetAsync("P-2", other);
        await PlanAsync(Daily() with { LocalMinute = Noon }, asset);
        var team = await Admin.PostAsync("teams", new { facilityId = other, name = "North" });
        Assert.Equal(HttpStatusCode.Created, team.Status);
        await SetTeamAsync(team.Id, Member);
        await PlanAsync(Daily() with { AssigneeId = null, TeamId = team.Id, LocalMinute = Eight }, asset);
        var manager = await SignInAsync("manager", Role.Planner);
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);

        var impact = await manager.Client.ReadAsync($"leave-requests/{leave.Id}/impact");

        Assert.Equal((1, 0), TotalsOf(impact));
        var conflict = Assert.Single(ConflictsOf(impact));
        Assert.Equal(At(Tomorrow, Noon), conflict.GetProperty("dueAt").GetDateTimeOffset());
        Assert.All(
            ["maintenance", "work", "bookingId"],
            name => Assert.Equal(JsonValueKind.Null, conflict.GetProperty(name).ValueKind));
        Assert.Empty(DeputiesOf(conflict));
    }

    /// <summary>
    /// What the person has by a plan is a time without a name for a planner whose limit leaves its type out. What nobody has
    /// is not mentioned then.
    /// </summary>
    [Fact]
    public async Task MaintenanceOutsideTheLimitOfThePlannerIsATimeWithoutAName()
    {
        var calibration = await TypeOfAsync("calibration");
        await PlanAsync(Daily() with { LocalMinute = Noon, WorkTypeId = calibration });
        var team = await CreateTeamAsync(Member);
        await PlanAsync(
            Daily() with { AssigneeId = null, TeamId = team, LocalMinute = Eight, WorkTypeId = calibration },
            await AddAssetAsync("P-2"));
        var narrow = await SignInAsync("narrow", Role.Planner);
        await LimitToAsync(narrow.Member, "corrective");
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        Assert.Equal((2, 2), TotalsOf(await ReadImpactAsync(leave.Id)));

        var impact = await narrow.Client.ReadAsync($"leave-requests/{leave.Id}/impact");

        Assert.Equal((1, 0), TotalsOf(impact));
        Assert.True(impact.GetProperty("isComplete").GetBoolean());
        var conflict = Assert.Single(ConflictsOf(impact));
        Assert.Equal(At(Tomorrow, Noon), conflict.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, conflict.GetProperty("maintenance").ValueKind);
        Assert.Empty(DeputiesOf(conflict));
    }

    /// <summary>
    /// Seven daily plans have more periods in a year than one look reads. The very urgent ones are read all the same,
    /// also those at the end of the year.
    /// </summary>
    [Fact]
    public async Task ALongLeaveReadsTheMostUrgentAndTheFirstPeriodsAndSaysSo()
    {
        var second = await SignInAsync("second", Role.Technician);
        await SetProfileAsync(second.Member, [], WorkType);
        var special = await Admin.PostAsync("work-types", new { name = "Pressure test" });
        Assert.Equal(HttpStatusCode.Created, special.Status);
        await CopyPlanAsync(await PlanAsync(Daily()), count: 6, "UTC");
        var urgent = await PlanAsync(
            Daily() with { WorkTypeId = special.Id, Unit = "Month", LocalMinute = Noon, Priority = "VeryHigh" },
            await AddAssetAsync("P-2"));
        var last = Tomorrow.AddDays(YearOfDays - 1);
        var leave = await AskForLeaveAsync(Technician, Tomorrow, last);

        var impact = await ReadImpactAsync(leave.Id);

        Assert.False(impact.GetProperty("isComplete").GetBoolean());
        var months = Enumerable.Range(0, 13).Select(month => Tomorrow.AddMonths(month)).Where(day => day <= last).ToList();
        Assert.Equal((MostPeriods, months.Count), TotalsOf(impact));
        Assert.Equal(
            months.Select(day => (urgent, (string?)Text(day))), ConflictsOf(impact).Take(months.Count).Select(PeriodOf));
        Assert.Equal(Text(Tomorrow), PeriodOf(ConflictsOf(impact)[months.Count]).Day);

        // The decision has the same answer.
        Assert.False((await ApproveAsync(leave)).GetProperty("isComplete").GetBoolean());
    }

    /// <summary>With too many records, a period that has one must not look as if it still came.</summary>
    [Fact]
    public async Task ManyRecordsEndTheLookEarlierAndPromiseNothingWrong()
    {
        await CopyPlanAsync(await PlanAsync(Daily()), count: 6, "UTC");
        await Organization.ExecuteAsync(
            """
            INSERT INTO org.maintenance_occurrences
                (id, tenant_id, plan_id, revision_id, period_on, first_due_at, due_at, state)
            SELECT gen_random_uuid(), tenant_id, plan_id, id, $2::date + day, $3 + day * interval '1 day',
                $3 + day * interval '1 day', 'Missed'
            FROM org.maintenance_plan_revisions, generate_series(0, $4) AS day WHERE tenant_id = $1
            """, Organization.Id, Tomorrow, At(Tomorrow), YearOfDays);
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow.AddDays(YearOfDays - 1));

        var impact = await ReadImpactAsync(leave.Id);

        Assert.Equal((0, 0), TotalsOf(impact));
        Assert.False(impact.GetProperty("isComplete").GetBoolean());
    }

    private static (Guid Plan, string? Day) PeriodOf(JsonElement conflict)
    {
        var maintenance = conflict.GetProperty("maintenance");
        return (maintenance.GetProperty("planId").GetGuid(), TextOf(maintenance, "periodOn"));
    }
}
