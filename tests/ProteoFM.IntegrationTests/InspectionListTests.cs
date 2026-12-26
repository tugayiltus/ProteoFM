using System.Net;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Who finds which inspections.</summary>
public sealed class InspectionListTests(DatabaseFixture database) : InspectionTestBase(database)
{
    [Fact]
    public async Task EachStateHasItsList()
    {
        var procedure = await PublishedAsync();
        var now = DateTimeOffset.UtcNow;
        var late = (await BeginAsync(
            Technician.Client, Alone(procedure, Technician.Member, dueAt: now.AddDays(-1)))).Id;
        var open = (await BeginAsync(
            Technician.Client, Alone(procedure, Technician.Member, dueAt: now.AddDays(1)))).Id;
        var cancelled = await OwnAsync(procedure);
        await CancelAsync(Admin, cancelled);
        var work = await StartedWorkAsync(procedure);
        var handedIn = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await AnswerAsync(handedIn, YesNo(Seal, true), Seal);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(Technician.Client, handedIn, "submit")).Status);
        await ActAsync(Technician.Client, work, "hold", version => new { version, reason = "Parts" });
        var lateWork = await OfWorkAsync(procedure);
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET due_at = now() - interval '1 day' "
            + "WHERE id = (SELECT work_order_id FROM org.inspections WHERE id = $1)",
            lateWork);

        Assert.Equal([lateWork, handedIn, cancelled, open, late], await ListAsync(Admin, ""));
        Assert.Equal([lateWork, open, late], await ListAsync(Admin, "state=Open"));
        Assert.Equal([lateWork, late], await ListAsync(Admin, "state=Late"));
        Assert.Equal([handedIn], await ListAsync(Admin, "state=HandedIn"));
        Assert.Equal([cancelled], await ListAsync(Admin, "state=Cancelled"));
        Assert.Equal([cancelled, open], await ListAsync(Admin, "page=2&pageSize=2"));
        Assert.Equal(HttpStatusCode.BadRequest, (await Admin.GetAsync($"{Inspections}?state=9")).Status);
    }

    /// <summary>The form tells as much as the work does, so it is closed to the same people.</summary>
    [Fact]
    public async Task TheFormOfSensitiveWorkShowsOnlyToItsTeam()
    {
        var category = (await Admin.PostAsync("request-categories", new { name = "Private", priority = "High" })).Id;
        var handler = await SignInAsync("handler", Role.Planner);
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = await PublishedAsync(), number = 1 }), ("categoryId", category),
            ("assignment", new { assigneeId = Technician.Member }));
        await ActAsync(Technician.Client, work, "start");
        var id = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        Assert.Equal([id], await ListAsync(Admin, ""));

        var team = await CreateTeamAsync(handler.Member, Technician.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category, team)).Status);

        Assert.Empty(await ListAsync(Admin, ""));
        foreach (var part in new[] { "", "/procedure", "/pdf" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Inspections}/{id}{part}")).Status);
        }

        Assert.Equal([id], await ListAsync(handler.Client, ""));
        Assert.Equal([id], await ListAsync(Technician.Client, "mine=true"));
    }

    [Fact]
    public async Task OthersSeeNothing()
    {
        var procedure = await PublishedAsync();
        var id = await OwnAsync(procedure);
        var ofWork = await OfWorkAsync(procedure);
        var other = await SignInAsync("other", Role.Technician);
        var planner = await SignInAsync("planner", Role.Planner);
        var requester = await SignInAsync("req", Role.Requester);
        var elsewhere = await Admin.AddFacilityAsync("OTHER");
        var neighbour = await SignInAsync("neighbour", Role.Requester);
        await Organization.GrantAsync(neighbour.Member, elsewhere, Role.Planner);
        var strangers = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(strangers), strangers);

        Assert.Equal([ofWork, id], await ListAsync(Technician.Client, "mine=true"));
        Assert.Equal([ofWork, id], await ListAsync(planner.Client, $"facilityId={Organization.FacilityId}"));
        Assert.Empty(await ListAsync(planner.Client, "mine=true"));
        Assert.Empty(await ListAsync(planner.Client, $"facilityId={elsewhere}"));
        Assert.Empty(await ListAsync(other.Client, ""));
        Assert.Empty(await ListAsync(neighbour.Client, ""));
        Assert.Empty(await ListAsync(stranger, ""));
        Assert.Equal(Forbidden, (await requester.Client.GetAsync(Inspections)).Refusal);
        foreach (var person in new[] { other.Client, neighbour.Client, stranger })
        {
            Assert.Equal(NotFound, (await person.GetAsync($"{Inspections}/{id}")).Refusal);
            Assert.Equal(NotFound, (await person.GetAsync($"{Inspections}/{id}/procedure")).Refusal);
        }
    }

    private static async Task<IEnumerable<Guid>> ListAsync(OrganizationClient person, string query) =>
        ItemsOf(await person.ReadAsync($"{Inspections}?{query}")).Select(row => row.GetProperty("id").GetGuid());
}
