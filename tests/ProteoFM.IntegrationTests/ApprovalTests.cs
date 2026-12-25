using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ApprovalTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");
    private static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private OrganizationClient requester = null!;
    private OrganizationClient planner = null!;
    private Guid technician;
    private Guid category;
    private Guid workType;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        requester = await SignInAsync("requester", Role.Requester);
        planner = await SignInAsync("planner", Role.Planner);
        technician = await admin.AddMemberAsync("tech", Role.Technician);
        category = (await admin.PostAsync("request-categories", new { name = "Heating", priority = "High" })).Id;
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task AnApprovalKeepsTheRecordAndItsNumber()
    {
        var sent = await SendAsync("No heat");

        var approved = await ApproveAsync(planner, sent.Id, assignee: technician, message: "Tomorrow", note: "secret");
        var read = await requester.ReadAsync($"requests/mine/{sent.Id}");

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal(sent.Id, approved.Id);
        Assert.Equal(sent.Body.GetProperty("number").GetString(), approved.Body.GetProperty("number").GetString());
        Assert.Equal("Assigned", approved.Body.GetProperty("status").GetString());
        Assert.Equal("Accepted", read.GetProperty("status").GetString());
        Assert.Equal("Tomorrow", read.GetProperty("message").GetString());
        Assert.False(read.GetProperty("canChange").GetBoolean());
        Assert.DoesNotContain("secret", read.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(1L, await CountAsync());
        Assert.Equal(
            "Low/corrective",
            await organization.ExecuteAsync(
                "SELECT w.priority || '/' || t.key FROM org.work_orders w JOIN org.work_types t ON t.id = w.work_type_id "
                + "WHERE w.id = $1", sent.Id));
    }

    [Fact]
    public async Task AQueueWithoutAPersonLeavesTheWorkOpen()
    {
        var team = await AddTeamAsync(organization.FacilityId, "Heating team");
        var sent = await SendAsync("No heat");

        var approved = await ApproveAsync(planner, sent.Id, team: team);

        Assert.Equal("Open", approved.Body.GetProperty("status").GetString());
    }

    [Fact]
    public async Task OfTwoApprovalsAtOnceOneWins()
    {
        var sent = await SendAsync("No heat");

        var answers = await Task.WhenAll(
            ApproveAsync(planner, sent.Id, assignee: technician), ApproveAsync(admin, sent.Id));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
        Assert.Equal(1L, await CountAsync());
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 AND action = 'request.approved'", sent.Id));
    }

    [Fact]
    public async Task AnApprovalAndACancellationAtOnceLetOneWin()
    {
        var sent = await SendAsync("No heat");

        var answers = await Task.WhenAll(
            ApproveAsync(planner, sent.Id),
            requester.PostAsync($"requests/mine/{sent.Id}/cancel", new { version = 1 }));

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
        Assert.Equal(2, await organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", sent.Id));
    }

    [Fact]
    public async Task ARejectionNeedsAReasonAndIsFinal()
    {
        var sent = await SendAsync("No heat");

        var empty = await RejectAsync(sent.Id, " ");
        var rejected = await RejectAsync(sent.Id, "Not ours");
        var read = await requester.ReadAsync($"requests/mine/{sent.Id}");

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), empty.Refusal);
        Assert.Equal(["reason"], empty.Fields);
        Assert.Equal("Rejected", rejected.Body.GetProperty("status").GetString());
        Assert.Equal("Rejected", read.GetProperty("status").GetString());
        Assert.Equal("Not ours", read.GetProperty("message").GetString());
        Assert.DoesNotContain("secret", read.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(WrongStatus, (await ApproveAsync(planner, sent.Id, version: rejected.Version)).Refusal);
    }

    [Fact]
    public async Task ATargetThatDoesNotFitLeavesTheRequestWaiting()
    {
        var other = await admin.AddFacilityAsync("OTHER");
        var foreignTeam = await AddTeamAsync(other, "Other team");
        var team = await AddTeamAsync(organization.FacilityId, "Heating team");
        var department = (await admin.PostAsync("departments", new { code = "D", name = "D" })).Id;
        var noTechnician = await admin.MemberAsync($"planner@{organization.Slug}.test");
        var foreigner = await admin.AddMemberAsync("foreigner", Role.Technician);
        await organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2", other, foreigner);
        var gone = await admin.AddMemberAsync("gone", Role.Technician);
        await organization.DeactivateMemberAsync($"gone@{organization.Slug}.test");
        var sent = await SendAsync("No heat");

        await AssertWrongAsync("assigneeId", ApproveAsync(planner, sent.Id, assignee: noTechnician));
        await AssertWrongAsync("assigneeId", ApproveAsync(planner, sent.Id, assignee: foreigner));
        await AssertWrongAsync("assigneeId", ApproveAsync(planner, sent.Id, assignee: gone));
        await AssertWrongAsync("teamId", ApproveAsync(planner, sent.Id, team: foreignTeam));
        await AssertWrongAsync("departmentId", ApproveAsync(planner, sent.Id, department: Guid.NewGuid()));
        await AssertWrongAsync("departmentId", ApproveAsync(planner, sent.Id, team: team, department: department));
        await AssertWrongAsync("workTypeId", ApproveAsync(planner, sent.Id, type: Guid.NewGuid()));

        var read = await requester.ReadAsync($"requests/mine/{sent.Id}");
        Assert.Equal("Waiting", read.GetProperty("status").GetString());
        Assert.Equal(1, read.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task OnlyThePlannerOfTheFacilityDecides()
    {
        var other = await admin.AddFacilityAsync("OTHER");
        var foreign = await SignInAsync("foreign", Role.Planner);
        await organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $1 WHERE membership_id = $2",
            other, await admin.MemberAsync($"foreign@{organization.Slug}.test"));
        var sent = await SendAsync("No heat");

        Assert.Equal(NotFound, (await ApproveAsync(foreign, sent.Id)).Refusal);
        Assert.Equal(0, (await foreign.ReadAsync("approvals")).GetProperty("total").GetInt32());
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await ApproveAsync(requester, sent.Id)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"), (await requester.GetAsync("approvals")).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await ApproveAsync(planner, sent.Id, version: 7)).Refusal);
    }

    [Fact]
    public async Task TheQueueShowsTheOldestFirstWithSimilarRecordsAndFilters()
    {
        var first = await SendAsync("No heat");
        var second = await SendAsync("Still cold");
        var decided = await SendAsync("Broken lamp");
        await RejectAsync(decided.Id, "Not ours");
        await organization.ExecuteAsync(
            "UPDATE org.work_orders SET created_at = created_at - interval '3 days' WHERE id = $1", first.Id);

        var queue = await planner.ReadAsync("approvals");
        var items = queue.GetProperty("items").EnumerateArray().ToList();

        Assert.Equal([first.Id, second.Id], IdsOf(queue));
        Assert.Equal([second.Id], items[0].GetProperty("similar").EnumerateArray().Select(row => row.GetProperty("id").GetGuid()));
        Assert.Equal("Heating", items[0].GetProperty("categoryName").GetString());
        Assert.Equal("High", items[0].GetProperty("priority").GetString());
        Assert.NotEmpty(items[0].GetProperty("requesterName").GetString()!);
        Assert.Equal([second.Id], IdsOf(await planner.ReadAsync("approvals?search=still")));
        Assert.Equal([first.Id], IdsOf(await planner.ReadAsync(
            $"approvals?search={first.Body.GetProperty("number").GetString()}")));
        Assert.Equal([first.Id], IdsOf(await planner.ReadAsync(
            $"approvals?createdBefore={DateTimeOffset.UtcNow.AddDays(-1):yyyy-MM-ddTHH:mm:ssZ}")));
        Assert.Empty(IdsOf(await planner.ReadAsync($"approvals?categoryId={Guid.NewGuid()}")));
        Assert.Empty(IdsOf(await planner.ReadAsync($"approvals?facilityId={Guid.NewGuid()}")));
    }

    private static List<Guid> IdsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid())];

    private static async Task AssertWrongAsync(string field, Task<Answer> request)
    {
        var answer = await request;
        Assert.Equal(WrongTarget, answer.Refusal);
        Assert.Equal([field], answer.Fields);
    }

    private Task<Answer> ApproveAsync(
        OrganizationClient person, Guid id, Guid? assignee = null, Guid? team = null, Guid? department = null,
        Guid? type = null, string? message = null, string? note = null, int version = 1) =>
        person.PostAsync($"work-orders/{id}/approve", new
        {
            version,
            priority = "Low",
            workTypeId = type ?? workType,
            assignment = new { assigneeId = assignee, teamId = team, departmentId = department },
            message,
            internalNote = note,
        });

    private Task<Answer> RejectAsync(Guid id, string reason) =>
        planner.PostAsync($"work-orders/{id}/reject", new { version = 1, reason, internalNote = "secret" });

    private Task<object?> CountAsync() =>
        organization.ExecuteAsync("SELECT count(*) FROM org.work_orders WHERE tenant_id = $1", organization.Id);

    private async Task<Guid> AddTeamAsync(Guid facilityId, string name)
    {
        var team = await admin.PostAsync("teams", new { facilityId, name });
        Assert.Equal(HttpStatusCode.Created, team.Status);
        return team.Id;
    }

    private async Task<OrganizationClient> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return new OrganizationClient(await api.SignInAsync(organization, email), organization);
    }

    private async Task<Answer> SendAsync(string title)
    {
        var sent = await requester.PostAsync(
            "requests",
            new { facilityId = organization.FacilityId, categoryId = category, title, description = "The room stays cold." });
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        return sent;
    }
}
