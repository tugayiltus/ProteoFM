using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Known results of the reports about work and its promises.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ReportOperationsTests(DatabaseFixture database) : ReportTestBase(database)
{
    private const string Escalation = "Water in the lift.";

    [Fact]
    public async Task R01CountsWorkAndLeavesOutRequestsThatNeverBecameWork()
    {
        await CreateAsync();
        await EndRequestsAsync();

        Assert.Equal(["Cancelled", "Pump"], (await Admin.ReportAsync("R01")).Titles.Order());
    }

    [Fact]
    public async Task R02CountsWhatWasClosedInTheDays()
    {
        await CloseAtAsync(await CreateAsync(), Now.AddDays(-2));
        await CloseAtAsync(await CreateAsync(), Now.AddDays(-40));
        await CreateAsync();

        Assert.Equal(1, (await Admin.ReportAsync("R02")).Value);
    }

    [Fact]
    public async Task R03AndR04CountOpenAndLateWork()
    {
        await SetDueAsync(await AddWorkAsync(Organization.FacilityId, "Late"), Now.AddHours(-1));
        await SetDueAsync(await AddWorkAsync(Organization.FacilityId, "In time"), Now.AddHours(1));
        await CloseAtAsync(await CreateAsync(), Now.AddDays(-1));

        Assert.Equal(["Late", "In time"], (await Admin.ReportAsync("R03")).Titles);
        Assert.Equal(["Late"], (await Admin.ReportAsync("R04")).Titles);
    }

    [Fact]
    public async Task R05IsTheAverageOfWhatWasAssignedAndShowsTheRestAsAGap()
    {
        await AssignAfterAsync(30);
        await AssignAfterAsync(10);
        await CreateAsync();

        var report = await Admin.ReportAsync("R05");

        Assert.Equal((20m, 40m, 2m), Rounded(report));
        Assert.True(report.HasGaps);
        Assert.Equal(3, report.Rows.Count);
    }

    [Fact]
    public async Task R06AndR07MeasureThePromises()
    {
        await PublishAsync();
        await CloseAsync(await AssignAfterAsync(20), 10);
        await CloseAsync(await AssignAfterAsync(40), 300);

        Assert.Equal((30m, 60m, 2m), Rounded(await Admin.ReportAsync("R06")));
        Assert.Equal((50m, 1m, 2m), (await Admin.ReportAsync("R07")).Share);
    }

    [Fact]
    public async Task R08CountsEscalationsWithTheirReason()
    {
        await PublishAsync();
        var id = await CreateAsync(Member);
        Assert.Equal(
            HttpStatusCode.OK,
            (await MoveAsync(Admin, id, "escalate", version => new { version, reason = Escalation })).Status);

        var report = await Admin.ReportAsync("R08");

        Assert.Equal(1, report.Value);
        Assert.Equal($"By hand {Escalation}", Assert.Single(report.Rows).GetProperty("kind").GetString());
    }

    [Fact]
    public async Task R09IsTheTimeThatWorkWaited()
    {
        var id = await CreateAsync(Member);
        await MoveAsync(Technician, id, "start", version => new { version });
        await StepAsync(id, "hold", version => new { version, reason = "Parts", note = "Seal is missing." });
        Api.Clock.Advance(TimeSpan.FromHours(2));
        await StepAsync(id, "resume", version => new { version });
        Api.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(2, Math.Round((await Admin.ReportAsync("R09")).Value!.Value, 2));
    }

    /// <summary>Another team alone changes nothing for whoever waits. A new person begins the work again.</summary>
    [Fact]
    public async Task R09EndsAStopWithAnotherPersonAndNotWithAnotherTeam()
    {
        await AddPersonAsync("second", Role.Technician);
        var second = await Admin.MemberAsync($"second@{Organization.Slug}.test");
        var teamId = (await Admin.PostAsync("teams", new { facilityId = Organization.FacilityId, name = "Pumps" })).Id;
        var id = await CreateAsync(Member);
        await MoveAsync(Technician, id, "start", version => new { version });
        await StepAsync(id, "hold", version => new { version, reason = "Parts", note = "Seal is missing." });
        Api.Clock.Advance(TimeSpan.FromHours(1));
        await AssignAsync(id, version => new { version, assigneeId = Member, teamId });
        Api.Clock.Advance(TimeSpan.FromHours(1));
        await AssignAsync(id, version => new { version, assigneeId = second, teamId });
        Api.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(2, Math.Round((await Admin.ReportAsync("R09")).Value!.Value, 2));
    }

    [Fact]
    public async Task R15IsTheShareOfPreventiveWork()
    {
        await CreateAsync();
        await CreateAsync();
        await CreateAsync();
        var planned = await CreateAsync();
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET work_type_id = "
            + "(SELECT id FROM org.work_types WHERE tenant_id = $2 AND key = 'preventive') WHERE id = $1",
            planned, Organization.Id);

        Assert.Equal((25m, 1m, 4m), (await Admin.ReportAsync("R15")).Share);
    }

    /// <summary>The minutes come from times in the database, so the last digits are not exact.</summary>
    private static (decimal, decimal, decimal) Rounded(ReadReport report)
    {
        var (value, numerator, denominator) = report.Share;
        return (Math.Round(value!.Value, 2), Math.Round(numerator!.Value, 2), denominator!.Value);
    }

    private async Task<Guid> AssignAfterAsync(int minutes)
    {
        var id = await CreateAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(minutes));
        Assert.Equal(
            HttpStatusCode.OK,
            (await MoveAsync(Admin, id, "assignment", version => new { version, assigneeId = Member })).Status);
        return id;
    }

    private async Task AssignAsync(Guid id, Func<int, object> body) =>
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(Admin, id, "assignment", body)).Status);

    private async Task CloseAsync(Guid id, int minutes)
    {
        Api.Clock.Advance(TimeSpan.FromMinutes(minutes));
        await DeliverAsync(id);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(Admin, id, "close", version => new { version })).Status);
    }

    private async Task StepAsync(Guid id, string step, Func<int, object> body) =>
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(Technician, id, step, body)).Status);
}
