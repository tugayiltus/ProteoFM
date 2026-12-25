using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class AssignmentTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");
    private static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private Guid workType;
    private Guid category;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
        category = (await admin.PostAsync("request-categories", new { name = "Heating", priority = "High" })).Id;
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task ANewPersonTakesTheWorkFromTheOldOne()
    {
        var (first, one) = await SignInAsync("first", Role.Technician);
        var (second, two) = await SignInAsync("second", Role.Technician);
        var work = await CreateAsync(new Work("Pump", Assignee: one));

        var moved = await AssignAsync(work.Id, 1, assignee: two);

        Assert.Equal((HttpStatusCode.OK, "Assigned"), (moved.Status, StatusOf(moved)));
        Assert.Equal(NotFound, (await first.GetAsync($"work-orders/{work.Id}")).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync($"work-orders/{work.Id}")).Status);
        var history = await admin.ReadAsync($"work-orders/{work.Id}/history");
        var last = history.GetProperty("items")[0];
        Assert.Equal("work_order.assigned", last.GetProperty("action").GetString());
        Assert.Equal(NameOf("first"), last.GetProperty("fromName").GetString());
        Assert.Equal(NameOf("second"), last.GetProperty("toName").GetString());
    }

    [Fact]
    public async Task WithoutAPersonTheWorkIsOpenAgain()
    {
        var (_, member) = await SignInAsync("tech", Role.Technician);
        var team = await AddTeamAsync(organization.FacilityId, "Heating", member);
        var work = await CreateAsync(new Work("Pump", Assignee: member));

        var open = await AssignAsync(work.Id, 1, team: team);

        Assert.Equal("Open", StatusOf(open));
        Assert.Equal(team, open.Body.GetProperty("team").GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, open.Body.GetProperty("assignee").ValueKind);
    }

    [Theory]
    [InlineData("Viewed")]
    [InlineData("InProgress")]
    [InlineData("OnHold")]
    public async Task ANewPersonStartsFromTheBeginningAndTheSameOneGoesOn(string status)
    {
        var (_, one) = await SignInAsync("first", Role.Technician);
        var (_, two) = await SignInAsync("second", Role.Technician);
        var team = await AddTeamAsync(organization.FacilityId, "Heating", one);
        var work = await CreateAsync(new Work("Pump", Assignee: one));
        await SetStatusAsync(work.Id, status);

        Assert.Equal(status, StatusOf(await AssignAsync(work.Id, 1, assignee: one, team: team)));
        var moved = (await admin.ReadAsync($"work-orders/{work.Id}/history")).GetProperty("items")[0];
        Assert.Equal(JsonValueKind.Null, moved.GetProperty("toName").ValueKind);
        Assert.Equal("Assigned", StatusOf(await AssignAsync(work.Id, 2, assignee: two, team: team)));
    }

    [Theory]
    [InlineData("Postponed")]
    [InlineData("PendingReview")]
    [InlineData("Closed")]
    [InlineData("Cancelled")]
    public async Task WorkThatRestsOrHasEndedKeepsItsPerson(string status)
    {
        var (_, member) = await SignInAsync("tech", Role.Technician);
        var work = await CreateAsync(new Work("Pump"));
        await SetStatusAsync(work.Id, status);

        Assert.Equal(WrongStatus, (await AssignAsync(work.Id, 1, assignee: member)).Refusal);
        Assert.False((await admin.ReadAsync($"work-orders/{work.Id}")).GetProperty("canAssign").GetBoolean());
    }

    [Fact]
    public async Task OnlyAPlannerOfTheFacilityAssigns()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var work = await CreateAsync(new Work("Pump", Assignee: member));

        var refused = await person.PutAsync($"work-orders/{work.Id}/assignment", new { version = 1 });

        Assert.Equal(Forbidden, refused.Refusal);
        Assert.Equal(Forbidden, (await person.GetAsync($"work-orders/assignees?facilityId={organization.FacilityId}")).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await AssignAsync(work.Id, 7)).Refusal);
    }

    [Fact]
    public async Task APlannerFindsTheTechniciansOfTheFacilityAndNobodyElse()
    {
        var other = await admin.AddFacilityAsync("B");
        var (planner, _) = await SignInAsync("planner", Role.Planner);
        var (_, here) = await SignInAsync("here", Role.Technician);
        var (_, elsewhere) = await SignInAsync("elsewhere", Role.Requester);
        await GrantAsync(elsewhere, other, Role.Technician);
        var (_, closed) = await SignInAsync("closed", Role.Technician);
        await organization.ExecuteAsync("UPDATE identity.memberships SET is_active = false WHERE id = $1", closed);

        var address = $"work-orders/assignees?facilityId={organization.FacilityId}";
        Assert.Equal([here], IdsOf(await planner.ReadAsync(address)));
        Assert.Empty(IdsOf(await planner.ReadAsync($"{address}&search=nobody")));
        Assert.Equal(
            WrongTarget, (await AssignAsync((await CreateAsync(new Work("Pump"))).Id, 1, assignee: elsewhere)).Refusal);
    }

    [Fact]
    public async Task OfTwoClaimsAtTheSameTimeOneWins()
    {
        var (first, one) = await SignInAsync("first", Role.Technician);
        var (second, two) = await SignInAsync("second", Role.Technician);
        var team = await AddTeamAsync(organization.FacilityId, "Heating", one, two);
        var work = await CreateAsync(new Work("Pump", Team: team));
        Assert.True((await first.ReadAsync($"work-orders/{work.Id}")).GetProperty("canClaim").GetBoolean());

        var answers = await Task.WhenAll(ClaimAsync(first, work.Id), ClaimAsync(second, work.Id));

        var winner = Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal("Assigned", StatusOf(winner));
        Assert.False(winner.Body.GetProperty("canClaim").GetBoolean());
        Assert.Equal(WrongStatus, Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK).Refusal);
        var loser = answers[0].Status == HttpStatusCode.OK ? second : first;
        Assert.Empty(IdsOf(await loser.ReadAsync("work-orders")));
    }

    [Fact]
    public async Task OnlyATechnicianOfTheQueueClaims()
    {
        var other = await admin.AddFacilityAsync("B");
        var (outsider, _) = await SignInAsync("outsider", Role.Technician);
        var (planner, planning) = await SignInAsync("planner", Role.Planner);
        var (elsewhere, moved) = await SignInAsync("elsewhere", Role.Requester);
        await GrantAsync(moved, other, Role.Technician);
        var team = await AddTeamAsync(organization.FacilityId, "Heating", planning, moved);
        var work = await CreateAsync(new Work("Pump", Team: team));

        Assert.Equal(NotFound, (await ClaimAsync(outsider, work.Id)).Refusal);
        Assert.Equal(NotFound, (await ClaimAsync(elsewhere, work.Id)).Refusal);
        Assert.Equal(Forbidden, (await ClaimAsync(planner, work.Id)).Refusal);
        Assert.Equal(Forbidden, (await ClaimAsync(admin, work.Id)).Refusal);
        Assert.False((await planner.ReadAsync($"work-orders/{work.Id}")).GetProperty("canClaim").GetBoolean());
    }

    [Fact]
    public async Task ADepartmentIsAQueueToo()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var department = await AddDepartmentAsync(member);
        var work = await CreateAsync(new Work("Pump", Department: department));

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await ClaimAsync(person, work.Id, version: 2)).Refusal);
        Assert.Equal(member, (await ClaimAsync(person, work.Id)).Body.GetProperty("assignee").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task WhoeverLosesTheRoleLosesTheWorkAndThePlannerSeesIt()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var work = await CreateAsync(new Work("Pump", Assignee: member));
        await organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Requester' WHERE membership_id = $1", member);

        Assert.Equal(Forbidden, (await person.GetAsync($"work-orders/{work.Id}")).Refusal);
        var seen = await admin.ReadAsync($"work-orders/{work.Id}");
        Assert.Equal("Assigned", seen.GetProperty("status").GetString());
        Assert.False(seen.GetProperty("assignee").GetProperty("isActive").GetBoolean());
        Assert.Equal(WrongTarget, (await AssignAsync(work.Id, 1, assignee: member)).Refusal);
        Assert.Equal("Open", StatusOf(await AssignAsync(work.Id, 1)));
    }

    private static List<Guid> IdsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid())];

    private static string? StatusOf(Answer answer) => answer.Body.GetProperty("status").GetString();

    private static Task<Answer> ClaimAsync(OrganizationClient person, Guid id, int version = 1) =>
        person.PostAsync($"work-orders/{id}/claim", new { version });

    private string NameOf(string name) => $"{name}@{organization.Slug}.test";

    private Task<Answer> AssignAsync(
        Guid id, int version, Guid? assignee = null, Guid? team = null, Guid? department = null) =>
        admin.PutAsync(
            $"work-orders/{id}/assignment",
            new { version, assigneeId = assignee, teamId = team, departmentId = department });

    private Task<object?> SetStatusAsync(Guid id, string status) => organization.ExecuteAsync(
        "UPDATE org.work_orders SET status = $1, solution = 'Done.', submitted_by = created_by, submitted_at = now(), "
        + "closed_at = CASE WHEN $1 = 'Closed' THEN now() END, "
        + "postponed_until = CASE WHEN $1 = 'Postponed' THEN now() + interval '1 day' END WHERE id = $2", status, id);

    private async Task<Guid> AddDepartmentAsync(Guid member)
    {
        var department = await admin.PostAsync("departments", new { code = "HV", name = "Heating" });
        Assert.Equal(HttpStatusCode.Created, department.Status);
        var saved = await admin.PutAsync(
            $"departments/{department.Id}/members", new { version = department.Version, memberIds = new[] { member } });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        return department.Id;
    }

    private object BodyOf(Work work, int? version = null) => new
    {
        version,
        facilityId = work.Facility ?? organization.FacilityId,
        locationId = work.Location,
        assetId = work.Asset,
        categoryId = work.Category,
        workTypeId = work.Type ?? workType,
        priority = work.Priority,
        title = work.Title,
        description = "What has to be done.",
        dueAt = work.Due,
        estimateMinutes = work.Estimate,
        assignment = new { assigneeId = work.Assignee, teamId = work.Team, departmentId = work.Department },
    };

    private async Task<Answer> CreateAsync(Work work)
    {
        var created = await admin.PostAsync("work-orders", BodyOf(work));
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created;
    }

    private async Task<(OrganizationClient Client, Guid Member)> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return (
            new OrganizationClient(await api.SignInAsync(organization, email), organization),
            await admin.MemberAsync(email));
    }

    private Task<object?> GrantAsync(Guid member, Guid facility, Role role) => organization.ExecuteAsync(
        "INSERT INTO identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at) "
        + "VALUES (gen_random_uuid(), $1, $2, $3, $4, now())", organization.Id, member, facility, role.ToString());

    private async Task<Guid> AddTeamAsync(Guid facilityId, string name, params Guid[] members)
    {
        var team = await admin.PostAsync("teams", new { facilityId, name });
        Assert.Equal(HttpStatusCode.Created, team.Status);
        if (members.Length > 0)
        {
            var saved = await admin.PutAsync($"teams/{team.Id}/members", new { version = team.Version, memberIds = members });
            Assert.Equal(HttpStatusCode.OK, saved.Status);
        }

        return team.Id;
    }

    private sealed record Work(
        string Title, Guid? Facility = null, Guid? Location = null, Guid? Asset = null, Guid? Category = null,
        Guid? Type = null, string Priority = "Medium", string? Due = null, int? Estimate = null, Guid? Assignee = null,
        Guid? Team = null, Guid? Department = null);
}
