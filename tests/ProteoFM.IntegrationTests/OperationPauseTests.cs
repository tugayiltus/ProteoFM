using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>A13, the paused work. Runs alone, because the sweep takes the due work of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class OperationPauseTests(DatabaseFixture database) : OperationTestBase(database)
{
    [Fact]
    public async Task APausedWorkShowsItsAgeReasonLastActionPersonAndAllItsWaiting()
    {
        var work = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await ActAsync(Admin, work, "postpone", version => new { version, until = Now.AddMinutes(30) });
        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        await using (var worker = CreateWorker())
        {
            await worker.GetRequiredService<DueSweep>().RunAsync(Token);
        }

        await ActAsync(Technician, work, "start");
        await HoldAsync(work, "Access", null);
        Api.Clock.Advance(TimeSpan.FromMinutes(20));
        await ActAsync(Technician, work, "resume");
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var since = Now;
        await HoldAsync(work, "Parts", "Waiting for a seal.");
        Api.Clock.Advance(TimeSpan.FromMinutes(40));
        await AddWorkAsync();

        var view = await Admin.OperationAsync("A13");

        var row = Assert.Single(view.Rows);
        Assert.Equal(
            ("HeldForParts", "Waiting for a seal.", since, 40m, 90m),
            (row.Term("HoldReason"), row.Text("Reason"), row.At("PausedAt"), row.Value("PausedMinutes"),
                row.Value("TotalWaitingMinutes")));
        Assert.Equal(
            ("ActionPaused", since, EmailOf("tech"), 1m),
            (row.Term("LastAction"), row.At("LastActionAt"), row.Text("Person"), row.Value("Works")));
        Assert.Equal((1m, 90m), (view.Totals.Value("Works"), view.Totals.Value("TotalWaitingMinutes")));
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        Assert.Equal("NoRight", (await planner.OperationAsync("A13")).Rows[0].Gap("Person"));
        Assert.Equal(["status"], (await Admin.TryOperationAsync("A13", "&status=OnHold")).Fields);

        await ActAsync(Technician, work, "resume");
        Assert.Empty((await Admin.OperationAsync("A13")).Rows);
    }

    [Fact]
    public async Task WorkThatGoesToSomebodyElseIsNoLongerPaused()
    {
        var work = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await ActAsync(Technician, work, "start");
        await HoldAsync(work, "Access", null);
        Api.Clock.Advance(TimeSpan.FromMinutes(6));
        await AssignAsync(work, Member, await CreateTeamAsync(Member));
        Api.Clock.Advance(TimeSpan.FromMinutes(4));

        // Another team alone changes nothing: the same person still waits.
        Assert.Equal(10m, Assert.Single((await Admin.OperationAsync("A13")).Rows).Value("PausedMinutes"));
        await AssignAsync(work, (await SignInAsync("second", Role.Technician)).Member);
        Assert.Empty((await Admin.OperationAsync("A13")).Rows);
        Api.Clock.Advance(TimeSpan.FromMinutes(10));
        await AssignAsync(work, Member);
        await ActAsync(Technician, work, "start");
        await HoldAsync(work, "Vendor", null);
        Api.Clock.Advance(TimeSpan.FromMinutes(7));

        var row = Assert.Single((await Admin.OperationAsync("A13")).Rows);

        // The time as assigned work is no waiting of a pause.
        Assert.Equal((7m, 17m), (row.Value("PausedMinutes"), row.Value("TotalWaitingMinutes")));
    }

    private Task<Answer> HoldAsync(Guid work, string reason, string? note) =>
        ActAsync(Technician, work, "hold", version => new { version, reason, note });
}
