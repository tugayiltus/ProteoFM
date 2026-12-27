using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The groups of the list, and what a row tells without the work being opened.</summary>
public sealed class WorkListTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    /// <summary>Whoever does not plan follows their own requests in the portal, not in the list of the work.</summary>
    [Fact]
    public async Task WorkOfTwoGroupsIsThereOnce()
    {
        var person = await SignInAsync("two", Role.Technician);
        var team = await CreateTeamAsync(person.Member);
        var both = await CreateWorkAsync(person.Member, team);
        var queued = await CreateWorkAsync(team: team);
        var planner = await SignInAsync("plan", Role.Planner);
        var request = await RequestAsync(planner.Client);
        // A request becomes work when it is approved. Until then it stands in no list of the work.
        foreach (var waiting in new[] { request, await RequestAsync(person.Client) })
        {
            await ActAsync(Admin, waiting, "approve", version => new
            {
                version,
                workTypeId = WorkType,
                priority = "High",
                assignment = new { assigneeId = (Guid?)null },
            });
        }

        await CreateWorkAsync();

        Assert.Equal([both], await IdsAsync(person.Client, "AssignedToMe"));
        Assert.Equal(Sorted(both, queued), await IdsAsync(person.Client, "MyTeams"));
        Assert.Empty(await IdsAsync(person.Client, "MyRequests"));
        Assert.Equal([request], await IdsAsync(planner.Client, "MyRequests"));
        Assert.Equal(Sorted(both, queued), await IdsAsync(person.Client, "AllMine"));
        Assert.Equal(2, (await person.Client.ReadAsync("work-orders?group=AllMine")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ADepartmentAndWhatAPersonEnteredAreGroupsToo()
    {
        var person = await SignInAsync("care", Role.Technician);
        var planner = await SignInAsync("plan", Role.Planner);
        var department = await Admin.PostAsync("departments", new { code = "D", name = "Care" });
        await Admin.PutAsync(
            $"departments/{department.Id}/members",
            new { version = department.Version, memberIds = new[] { person.Member } });
        var work = await CreateWorkAsync(planner: planner.Client);
        var given = await Admin.PutAsync(
            $"work-orders/{work}/assignment", new { version = 1, departmentId = department.Id });
        Assert.Equal(HttpStatusCode.OK, given.Status);

        Assert.Equal([work], await IdsAsync(person.Client, "MyDepartments"));
        Assert.Equal([work], await IdsAsync(planner.Client, "CreatedByMe"));
        Assert.Empty(await IdsAsync(Admin, "CreatedByMe"));
    }

    [Fact]
    public async Task ALookAtTheListMarksNothingAsRead()
    {
        var person = await SignInAsync("look", Role.Technician);
        var work = await CreateWorkAsync(person.Member);

        var row = Assert.Single(ItemsOf(await person.Client.ReadAsync("work-orders?group=AssignedToMe")));

        Assert.Equal("Assigned", TextOf(row, "status"));
        Assert.Equal("corrective", TextOf(row.GetProperty("workType"), "key"));
        Assert.False(string.IsNullOrEmpty(TextOf(row, "createdByName")));
        Assert.Equal("Assigned", await Organization.ExecuteAsync("SELECT status FROM org.work_orders WHERE id = $1", work));
        Assert.Equal([work], await StageAsync(person.Client, "New"));
        Assert.Empty(await StageAsync(person.Client, "Read"));
    }

    [Fact]
    public async Task TheFirstReadingIsRecordedOnce()
    {
        var person = await SignInAsync("look", Role.Technician);
        var work = await CreateWorkAsync(person.Member);

        var first = await ActAsync(person.Client, work, "view");
        var again = await person.Client.PostAsync($"work-orders/{work}/view", new { version = first.Version });
        Assert.Equal((HttpStatusCode.Conflict, "work_order.wrong_status"), again.Refusal);

        Assert.Equal([work], await StageAsync(person.Client, "Read"));
        var history = ItemsOf(await Admin.ReadAsync($"work-orders/{work}/history"));
        Assert.Single(history, row => TextOf(row, "action") == "work_order.viewed");
    }

    [Fact]
    public async Task ARowTellsTheMinutesThatAreLeftOrLate()
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            dueAt = Api.Clock.GetUtcNow().AddMinutes(30),
            estimateMinutes = 45,
            assignment = new { },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);

        var row = Assert.Single(ItemsOf(await Admin.ReadAsync("work-orders")));
        Assert.InRange(row.GetProperty("remainingMinutes").GetInt32(), 29, 30);
        Assert.Equal(45, row.GetProperty("estimateMinutes").GetInt32());

        Api.Clock.Advance(TimeSpan.FromMinutes(40));
        row = Assert.Single(ItemsOf(await Admin.ReadAsync("work-orders")));
        Assert.InRange(row.GetProperty("remainingMinutes").GetInt32(), -11, -10);

        await ActAsync(Admin, created.Id, "cancel", version => new { version, reason = "Not needed." });
        row = Assert.Single(ItemsOf(await Admin.ReadAsync("work-orders")));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("remainingMinutes").ValueKind);
    }

    private static IEnumerable<Guid> Sorted(params Guid[] ids) => ids.Order();

    private static Task<IEnumerable<Guid>> IdsAsync(OrganizationClient person, string group) =>
        FindAsync(person, $"group={group}");

    private static Task<IEnumerable<Guid>> StageAsync(OrganizationClient person, string stage) =>
        FindAsync(person, $"stage={stage}");

    private static async Task<IEnumerable<Guid>> FindAsync(OrganizationClient person, string filter) =>
        ItemsOf(await person.ReadAsync($"work-orders?{filter}")).Select(row => row.GetProperty("id").GetGuid()).Order();
}
