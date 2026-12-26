using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class WorkOrderTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");
    private static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string) Invalid = (HttpStatusCode.BadRequest, "validation.failed");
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
    public async Task WorkIsEnteredWithoutARequest()
    {
        var (_, tech) = await SignInAsync("tech", Role.Technician);

        var open = await CreateAsync(new Work("Paint the wall"));
        var assigned = await CreateAsync(
            new Work("Fix the door", Assignee: tech, Estimate: 10_080, Due: "2027-01-05T09:00:00+03:00"));

        Assert.Equal("Open", open.Body.GetProperty("status").GetString());
        Assert.False(open.Body.GetProperty("isRequest").GetBoolean());
        Assert.Equal("Assigned", assigned.Body.GetProperty("status").GetString());
        Assert.Equal(tech, assigned.Body.GetProperty("assignee").GetProperty("id").GetGuid());
        Assert.Equal(10_080, assigned.Body.GetProperty("estimateMinutes").GetInt32());
        Assert.Equal(
            new DateTimeOffset(2027, 1, 5, 6, 0, 0, TimeSpan.Zero),
            assigned.Body.GetProperty("dueAt").GetDateTimeOffset());
        Assert.NotEqual(
            open.Body.GetProperty("number").GetString(), assigned.Body.GetProperty("number").GetString());
    }

    [Fact]
    public async Task APersonSeesAllWorkWhereTheyPlanAndOnlyTheirOwnElsewhere()
    {
        var other = await admin.AddFacilityAsync("B");
        var (person, member) = await SignInAsync("both", Role.Planner);
        await GrantAsync(member, other, Role.Technician);
        var team = await AddTeamAsync(other, "Team B", member);
        var strangers = await AddTeamAsync(other, "Strangers");
        var here = await CreateAsync(new Work("Here"));
        var mine = await CreateAsync(new Work("Mine", Facility: other, Assignee: member));
        var queued = await CreateAsync(new Work("Queued", Facility: other, Team: team));
        var foreign = await CreateAsync(new Work("Foreign", Facility: other, Team: strangers));
        var loose = await CreateAsync(new Work("Loose", Facility: other));

        var seen = IdsOf(await person.ReadAsync("work-orders"));

        Assert.Equal([queued.Id, mine.Id, here.Id], seen);
        Assert.Equal(HttpStatusCode.OK, (await person.GetAsync($"work-orders/{mine.Id}")).Status);
        Assert.Equal(NotFound, (await person.GetAsync($"work-orders/{foreign.Id}")).Refusal);
        Assert.Equal(NotFound, (await person.GetAsync($"work-orders/{loose.Id}/history")).Refusal);

        // Seeing work is no right to change it.
        Assert.False((await person.ReadAsync($"work-orders/{mine.Id}")).GetProperty("canEdit").GetBoolean());
        Assert.Equal(Forbidden, (await UpdateAsync(person, mine.Id, new Work("Changed"))).Refusal);
        Assert.Equal(Forbidden, (await CancelAsync(person, mine.Id)).Refusal);
        Assert.Equal(Forbidden, (await person.PostAsync("work-orders", BodyOf(new Work("New", Facility: other)))).Refusal);
    }

    [Fact]
    public async Task WorkOfAQueueLeavesTheOthersWhenSomebodyHasIt()
    {
        var (first, member) = await SignInAsync("first", Role.Technician);
        var (second, colleague) = await SignInAsync("second", Role.Technician);
        var team = await AddTeamAsync(organization.FacilityId, "Heating", member, colleague);
        var work = await CreateAsync(new Work("Taken", Assignee: member, Team: team));

        Assert.Equal([work.Id], IdsOf(await first.ReadAsync("work-orders")));
        Assert.Empty(IdsOf(await second.ReadAsync("work-orders")));
    }

    [Fact]
    public async Task ARequesterHasNoListOfWork()
    {
        var (requester, _) = await SignInAsync("requester", Role.Requester);

        Assert.Equal(Forbidden, (await requester.GetAsync("work-orders")).Refusal);
    }

    [Fact]
    public async Task ARequestIsWorkOnlyAfterItsApproval()
    {
        var sent = await SendAsync("No heat");
        Assert.Empty(IdsOf(await admin.ReadAsync("work-orders")));

        await ApproveAsync(sent.Id);
        var work = await admin.ReadAsync($"work-orders/{sent.Id}");

        Assert.Equal([sent.Id], IdsOf(await admin.ReadAsync("work-orders")));
        Assert.True(work.GetProperty("isRequest").GetBoolean());
        Assert.Equal("Heating", work.GetProperty("category").GetProperty("name").GetString());

        // The person who asked chose a category, so one stays.
        var refused = await UpdateAsync(admin, sent.Id, new Work("No heat"), version: 2);
        Assert.Equal(Invalid, refused.Refusal);
        Assert.Equal(["categoryId"], refused.Fields);
    }

    [Fact]
    public async Task ThePlaceAndTheAssetBelongToTheFacility()
    {
        var other = await admin.AddFacilityAsync("B");
        var foreignRoom = await AddRoomAsync(other, "R-B");
        var foreignAsset = await AddAssetAsync(other, "A-B");
        var asset = await AddAssetAsync(organization.FacilityId, "A-A");
        var work = await CreateAsync(new Work("Pump", Asset: asset));

        await AssertWrongAsync("locationId", admin.PostAsync("work-orders", BodyOf(new Work("X", Location: foreignRoom))));
        await AssertWrongAsync("assetId", admin.PostAsync("work-orders", BodyOf(new Work("X", Asset: foreignAsset))));
        await AssertWrongAsync("facilityId", admin.PostAsync("work-orders", BodyOf(new Work("X", Facility: Guid.NewGuid()))));
        await AssertWrongAsync("workTypeId", admin.PostAsync("work-orders", BodyOf(new Work("X", Type: Guid.NewGuid()))));
        await AssertWrongAsync("categoryId", admin.PostAsync("work-orders", BodyOf(new Work("X", Category: Guid.NewGuid()))));
        await AssertWrongAsync("assetId", UpdateAsync(admin, work.Id, new Work("X", Asset: foreignAsset)));
    }

    [Fact]
    public async Task WorkWhoseAssetMovedAwayCanStillBeChanged()
    {
        var other = await admin.AddFacilityAsync("B");
        var room = await AddRoomAsync(other, "R-B");
        var asset = await AddAssetAsync(organization.FacilityId, "A-A");
        var work = await CreateAsync(new Work("Pump", Asset: asset));
        await organization.ExecuteAsync(
            "UPDATE org.assets SET facility_id = $1, location_id = $2 WHERE id = $3", other, room, asset);

        var changed = await UpdateAsync(admin, work.Id, new Work("Pump is loud", Asset: asset));

        // The work stays where it is, and does not take the new place of the asset.
        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal("Pump is loud", changed.Body.GetProperty("title").GetString());
        var kept = await organization.ExecuteAsync(
            "SELECT count(*) FROM org.work_orders WHERE id = $1 AND facility_id = $2 AND asset_id = $3 AND location_id IS NULL",
            work.Id, organization.FacilityId, asset);
        Assert.Equal(1L, kept);

        // Whoever takes the asset out cannot choose it again, and new work cannot name it here.
        Assert.Equal(HttpStatusCode.OK, (await UpdateAsync(admin, work.Id, new Work("Pump"), version: 2)).Status);
        await AssertWrongAsync("assetId", UpdateAsync(admin, work.Id, new Work("Pump", Asset: asset), version: 3));
        await AssertWrongAsync("assetId", admin.PostAsync("work-orders", BodyOf(new Work("X", Asset: asset))));
    }

    [Fact]
    public async Task AChangeKeepsWhatIsNoLongerOffered()
    {
        var asset = await AddAssetAsync(organization.FacilityId, "A-A");
        var work = await CreateAsync(new Work("Pump", Asset: asset, Category: category));
        await organization.ExecuteAsync("UPDATE org.assets SET is_active = false WHERE id = $1", asset);
        await organization.ExecuteAsync("UPDATE org.request_categories SET is_active = false WHERE id = $1", category);

        var changed = await UpdateAsync(admin, work.Id, new Work("Pump is loud", Asset: asset, Category: category));

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal("Pump is loud", changed.Body.GetProperty("title").GetString());
        await AssertWrongAsync("assetId", admin.PostAsync("work-orders", BodyOf(new Work("X", Asset: asset))));
        await AssertWrongAsync("categoryId", admin.PostAsync("work-orders", BodyOf(new Work("X", Category: category))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10_081)]
    public async Task AnEstimateHasLimits(int minutes)
    {
        var refused = await admin.PostAsync("work-orders", BodyOf(new Work("X", Estimate: minutes)));

        Assert.Equal(Invalid, refused.Refusal);
        Assert.Equal(["estimateMinutes"], refused.Fields);
    }

    [Fact]
    public async Task AnOldVersionChangesNothing()
    {
        var work = await CreateAsync(new Work("First"));
        Assert.Equal(2, (await UpdateAsync(admin, work.Id, new Work("Second"))).Version);

        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await UpdateAsync(admin, work.Id, new Work("Third"))).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await CancelAsync(admin, work.Id)).Refusal);
        Assert.Equal("Second", (await admin.ReadAsync($"work-orders/{work.Id}")).GetProperty("title").GetString());
    }

    [Theory]
    [InlineData("Closed")]
    [InlineData("Rejected")]
    [InlineData("Cancelled")]
    public async Task AFinalStateStays(string status)
    {
        var work = await CreateAsync(new Work("Done"));
        await organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = $1, closed_at = CASE WHEN $1 = 'Closed' THEN now() END WHERE id = $2",
            status, work.Id);

        var read = await admin.ReadAsync($"work-orders/{work.Id}");

        Assert.False(read.GetProperty("canEdit").GetBoolean());
        Assert.False(read.GetProperty("canCancel").GetBoolean());
        Assert.Equal(WrongStatus, (await UpdateAsync(admin, work.Id, new Work("X"))).Refusal);
        Assert.Equal(WrongStatus, (await CancelAsync(admin, work.Id)).Refusal);
    }

    [Fact]
    public async Task ACancellationNeedsAReasonAndStandsInTheHistory()
    {
        var work = await CreateAsync(new Work("Paint"));
        await UpdateAsync(admin, work.Id, new Work("Paint the wall"));

        var refused = await CancelAsync(admin, work.Id, " ", version: 2);
        var cancelled = await CancelAsync(admin, work.Id, "Not needed", version: 2);
        var history = (await admin.ReadAsync($"work-orders/{work.Id}/history")).GetProperty("items").EnumerateArray();

        Assert.Equal(Invalid, refused.Refusal);
        Assert.Equal(["reason"], refused.Fields);
        Assert.Equal("Cancelled", cancelled.Body.GetProperty("status").GetString());
        Assert.Equal("Not needed", cancelled.Body.GetProperty("cancelReason").GetString());
        Assert.Equal(
            ["work_order.cancelled", "work_order.updated", "work_order.created"],
            history.Select(row => row.GetProperty("action").GetString()));
        Assert.All(history, row => Assert.False(string.IsNullOrEmpty(row.GetProperty("actorName").GetString())));
    }

    [Theory]
    [InlineData("ışık")]
    [InlineData("IŞIK")]
    [InlineData("işik")]
    [InlineData("İŞİK")]
    public async Task ASearchFindsTurkishTextInCapitalsAndSmallLetters(string search)
    {
        var small = await CreateAsync(new Work("Koridorda ışık yanmıyor"));
        var capital = await CreateAsync(new Work("KORİDORDA IŞIK YANMIYOR"));
        await CreateAsync(new Work("Koridorda isik yok"));
        await admin.AddFacilityAsync("IŞIK HAN");

        await AssertFindsAsync($"search={Uri.EscapeDataString(search)}", capital, small);
        var places = await admin.ReadAsync($"locations?search={Uri.EscapeDataString(search)}");
        Assert.Equal(1, places.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task EveryFilterFindsItsWork()
    {
        var other = await admin.AddFacilityAsync("B");
        var (_, tech) = await SignInAsync("tech", Role.Technician);
        var team = await AddTeamAsync(organization.FacilityId, "Heating");
        var department = (await admin.PostAsync("departments", new { code = "D", name = "Care" })).Id;
        var asset = await AddAssetAsync(organization.FacilityId, "A-A");
        var inspection = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection'", organization.Id))!;
        var plain = await CreateAsync(new Work("Plain", Facility: other));
        var rich = await CreateAsync(new Work(
            "Rich 100%", Asset: asset, Category: category, Type: inspection, Priority: "VeryHigh", Assignee: tech,
            Team: team, Due: "2027-01-05T09:00:00Z"));
        var care = await CreateAsync(new Work("Care", Facility: other, Department: department));
        var number = rich.Body.GetProperty("number").GetString();

        await AssertFindsAsync("search=100%25", rich);
        await AssertFindsAsync($"search={number}", rich);
        await AssertFindsAsync("status=Assigned", rich);
        await AssertFindsAsync("priority=VeryHigh", rich);
        await AssertFindsAsync($"facilityId={organization.FacilityId}", rich);
        await AssertFindsAsync($"assetId={asset}", rich);
        await AssertFindsAsync($"teamId={team}", rich);
        await AssertFindsAsync($"departmentId={department}", care);
        await AssertFindsAsync($"assigneeId={tech}", rich);
        await AssertFindsAsync($"workTypeId={inspection}", rich);
        await AssertFindsAsync($"categoryId={category}", rich);
        await AssertFindsAsync("dueFrom=2027-01-05T09:00:00Z&dueTo=2027-01-05T09:00:01Z", rich);
        await AssertFindsAsync("dueTo=2027-01-05T09:00:00Z");
        await AssertFindsAsync("unassigned=true", care, plain);
        await AssertFindsAsync("unassigned=false", rich);
        await AssertFindsAsync("isRequest=true");
        await AssertFindsAsync("isRequest=false", care, rich, plain);
    }

    [Fact]
    public async Task EveryGroupHoldsTheWorkOfThePerson()
    {
        var (person, member) = await SignInAsync("person", Role.Planner);
        await GrantAsync(member, organization.FacilityId, Role.Technician);
        var team = await AddTeamAsync(organization.FacilityId, "Heating", member);
        var department = await admin.PostAsync("departments", new { code = "D", name = "Care" });
        await admin.PutAsync(
            $"departments/{department.Id}/members", new { version = department.Version, memberIds = new[] { member } });
        await CreateAsync(new Work("Of nobody"));
        var assigned = await CreateAsync(new Work("Assigned", Assignee: member));
        var ofTeam = await CreateAsync(new Work("Team", Team: team));
        var ofDepartment = await CreateAsync(new Work("Department", Department: department.Id));
        var created = await person.PostAsync("work-orders", BodyOf(new Work("Created")));
        var asked = await SendAsync("Asked", person);
        await ApproveAsync(asked.Id);

        Assert.Equal([assigned.Id], IdsOf(await person.ReadAsync("work-orders?group=AssignedToMe")));
        Assert.Equal([ofTeam.Id], IdsOf(await person.ReadAsync("work-orders?group=MyTeams")));
        Assert.Equal([ofDepartment.Id], IdsOf(await person.ReadAsync("work-orders?group=MyDepartments")));
        Assert.Equal([asked.Id], IdsOf(await person.ReadAsync("work-orders?group=MyRequests")));
        Assert.Equal([created.Id], IdsOf(await person.ReadAsync("work-orders?group=CreatedByMe")));
    }

    private static List<Guid> IdsOf(JsonElement page) =>
        [.. page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetGuid())];

    private static async Task AssertWrongAsync(string field, Task<Answer> request)
    {
        var answer = await request;
        Assert.Equal(WrongTarget, answer.Refusal);
        Assert.Equal([field], answer.Fields);
    }

    private static Task<Answer> CancelAsync(
        OrganizationClient person, Guid id, string reason = "Not needed", int version = 1) =>
        person.PostAsync($"work-orders/{id}/cancel", new { version, reason });

    private async Task AssertFindsAsync(string query, params Answer[] expected)
    {
        var page = await admin.ReadAsync($"work-orders?{query}");
        Assert.Equal(expected.Select(work => work.Id), IdsOf(page));
        Assert.Equal(expected.Length, page.GetProperty("total").GetInt32());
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

    private Task<Answer> UpdateAsync(OrganizationClient person, Guid id, Work work, int version = 1) =>
        person.PutAsync($"work-orders/{id}", BodyOf(work, version));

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

    private async Task<Guid> AddRoomAsync(Guid facilityId, string code)
    {
        var room = await admin.PostAsync(
            "locations", new { parentId = facilityId, kind = "Building", code, name = code });
        Assert.Equal(HttpStatusCode.Created, room.Status);
        return room.Id;
    }

    private async Task<Guid> AddAssetAsync(Guid facilityId, string code)
    {
        var kind = await admin.PostAsync("asset-categories", new { code, name = code });
        var asset = await admin.PostAsync(
            "assets", new { code, name = code, categoryId = kind.Id, facilityId, criticality = "Low" });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }

    private async Task<Answer> SendAsync(string title, OrganizationClient? person = null)
    {
        var sent = await (person ?? admin).PostAsync(
            "requests",
            new { facilityId = organization.FacilityId, categoryId = category, title, description = "The room is cold." });
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        return sent;
    }

    private async Task ApproveAsync(Guid id)
    {
        var approved = await admin.PostAsync(
            $"work-orders/{id}/approve", new { version = 1, priority = "Low", workTypeId = workType, assignment = new { } });
        Assert.Equal(HttpStatusCode.OK, approved.Status);
    }

    private sealed record Work(
        string Title, Guid? Facility = null, Guid? Location = null, Guid? Asset = null, Guid? Category = null,
        Guid? Type = null, string Priority = "Medium", string? Due = null, int? Estimate = null, Guid? Assignee = null,
        Guid? Team = null, Guid? Department = null);
}
