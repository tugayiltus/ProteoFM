using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Who hears about a leave. Runs alone, because the worker takes the events of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class LeaveNotificationTests(DatabaseFixture database, MailFixture mail)
    : PlanningTestBase(database), IClassFixture<MailFixture>
{
    private Person manager = null!;

    protected override IReadOnlyDictionary<string, string?> Settings => mail.Settings;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        manager = await SignInAsync("manager", Role.Planner);

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Fact]
    public async Task ThePlannersOfTheSiteHearOfARequestWithoutTheWork()
    {
        var elsewhere = await SignInAsync("elsewhere", Role.Planner);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1", elsewhere.Member,
            await Admin.AddFacilityAsync("B2"));
        await AddDayShiftAsync(Member);
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));

        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow.AddDays(1));
        await DeliverAsync();

        var told = Assert.Single(await LeavesAsync(manager.Client));
        Assert.Equal("LeaveRequested", TextOf(told, "kind"));
        Assert.All(
            ["workOrderId", "title", "number"], name => Assert.Equal(JsonValueKind.Null, told.GetProperty(name).ValueKind));
        var named = told.GetProperty("leave");
        Assert.Equal(leave.Id, named.GetProperty("id").GetGuid());
        Assert.Equal((Text(Tomorrow), Text(Tomorrow.AddDays(1))), (TextOf(named, "firstDay"), TextOf(named, "lastDay")));
        var sent = Assert.Single(await mail.WaitAsync(manager.Email, 1));
        Assert.Equal("A technician asks for leave", sent.Subject);
        Assert.Contains(TextOf(named, "name")!, sent.Text, StringComparison.Ordinal);
        Assert.Contains(Text(Tomorrow), sent.Text, StringComparison.Ordinal);
        Assert.Contains("https://fm.example.test/workforce?tab=leave", sent.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Pump leaks", sent.Text, StringComparison.Ordinal);

        Assert.Empty(await LeavesAsync(elsewhere.Client));
        Assert.Empty(await LeavesAsync(Technician));
        // The administrator only hears of it when the site has no planner.
        Assert.Empty(await LeavesAsync(Admin));
    }

    [Fact]
    public async Task WithoutAPlannerWhoeverManagesTheWorkHearsOfTheRequest()
    {
        await Organization.DeactivateMemberAsync(manager.Email);

        await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        await DeliverAsync();

        Assert.Equal("LeaveRequested", TextOf(Assert.Single(await LeavesAsync(Admin)), "kind"));
    }

    [Theory]
    [InlineData(true, "LeaveApproved", "Your leave was approved")]
    [InlineData(false, "LeaveRejected", "Your leave was rejected")]
    public async Task ThePersonHearsTheDecision(bool isApproved, string kind, string subject)
    {
        var leave = await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(manager.Client, leave, isApproved)).Status);

        await DeliverAsync();

        var told = Assert.Single(await LeavesAsync(Technician));
        Assert.Equal(kind, TextOf(told, "kind"));
        Assert.Equal(leave.Id, told.GetProperty("leave").GetProperty("id").GetGuid());
        var sent = Assert.Single(await mail.WaitAsync(EmailOf("tech"), 1));
        Assert.Equal(subject, sent.Subject);
        Assert.Contains("https://fm.example.test/workforce?tab=own", sent.Text, StringComparison.Ordinal);
        // The request was decided before anybody heard of it.
        Assert.Empty(await LeavesAsync(manager.Client));
    }

    [Fact]
    public async Task WhoWantsNoChangesOfStateHearsNothingOfALeave()
    {
        var saved = await manager.Client.PutAsync(
            "notification-preferences",
            new { comments = true, mentions = true, overdue = true, status = false, email = true });
        Assert.Equal(HttpStatusCode.OK, saved.Status);

        await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        await DeliverAsync();

        Assert.Empty(await LeavesAsync(manager.Client));
    }

    private static async Task<IReadOnlyList<JsonElement>> LeavesAsync(OrganizationClient person) =>
        [.. ItemsOf(await person.ReadAsync("notifications"))
            .Where(row => TextOf(row, "kind")!.StartsWith("Leave", StringComparison.Ordinal))];
}
