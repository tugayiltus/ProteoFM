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
    [Fact]
    public async Task TheMaintenanceOfThePersonIsInTheLookUntilItIsWork()
    {
        await AddDayShiftAsync(Member);
        var work = await AddWorkAsync();
        await BookAsync(work, Member, At(Tomorrow, Eight));
        var plan = await PlanAsync(Daily() with { LocalMinute = Noon, WarningDays = 2 });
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
        var plan = await PlanAsync(Daily() with { AssigneeId = null, LocalMinute = Noon });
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
        await PlanAsync(Daily() with { AssigneeId = null, LocalMinute = Noon }, asset);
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

    private static (Guid Plan, string? Day) PeriodOf(JsonElement conflict)
    {
        var maintenance = conflict.GetProperty("maintenance");
        return (maintenance.GetProperty("planId").GetGuid(), TextOf(maintenance, "periodOn"));
    }
}
