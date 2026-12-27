using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The limits by work type (ADR-0054). A planner of the whole organization loses the inspections.</summary>
public sealed class WorkTypeGrantTests(DatabaseFixture database, StorageFixture storage)
    : FindingTestBase(database), IClassFixture<StorageFixture>
{
    private const string Grants = "work-type-grants";
    private const string Hidden = "Pump leaks";

    private static readonly (HttpStatusCode, string) NotAllowed = (HttpStatusCode.Forbidden, "work_type_grant.not_allowed");

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    /// <summary>The list, the search, the figures, the files, the paper and the export follow the same rule at once.</summary>
    [Fact]
    public async Task ALimitNarrowsEverythingTogether()
    {
        var work = await CreateWorkAsync();
        var kept = await CreateOfTypeAsync("calibration", "Scale is wrong");
        var file = await AttachAsync(work);
        await Organization.PassFilesAsync();
        Assert.Equal((2, 2, 2, 2, 2), await CountAsync(Planner.Client));
        Assert.Contains(Hidden, await ExportAsync(Planner.Client), StringComparison.Ordinal);
        Assert.Equal(TestImages.Pdf, await Planner.Client.ReadBytesAsync($"files/{file}/content"));

        await LimitAsync(Planner.Member, "calibration", "inspection");

        Assert.Equal((1, 1, 1, 1, 1), await CountAsync(Planner.Client));
        Assert.Equal(kept, IdOf(Assert.Single(ItemsOf(await Planner.Client.ReadAsync("work-orders")))));
        Assert.Empty(ItemsOf(await Planner.Client.ReadAsync("work-orders?search=leaks")));
        Assert.DoesNotContain(Hidden, await ExportAsync(Planner.Client), StringComparison.Ordinal);
        foreach (var path in new[] { "", "/pdf", "/history", "/comments", "/files", "/time-entries", "/dependents" })
        {
            Assert.Equal((path, NotFound), (path, (await Planner.Client.GetAsync($"work-orders/{work}{path}")).Refusal));
        }

        Assert.Equal(NotFound, (await Planner.Client.GetAsync($"files/{file}/content")).Refusal);
        Assert.DoesNotContain(
            ItemsOf(await Planner.Client.ReadAsync("activities")), row => row.ToString().Contains(Hidden, StringComparison.Ordinal));

        // The others see what they saw, and without the limit everything is back.
        Assert.Equal((2, 2, 2, 2, 2), await CountAsync(Admin));
        await LimitAsync(Planner.Member);
        Assert.Equal((2, 2, 2, 2, 2), await CountAsync(Planner.Client));
    }

    [Fact]
    public async Task AFormAndAFindingFollowTheirWork()
    {
        var inspection = await OfWorkAsync(await TwoQuestionsAsync());
        await HandInAsync(inspection);
        var finding = IdOf(Assert.Single(await FindingsOfAsync(inspection)));
        Assert.Equal(HttpStatusCode.OK, (await Planner.Client.GetAsync($"inspections/{inspection}")).Status);
        var link = await Planner.Client.PostAsync(
            $"inspections/{inspection}/result-links",
            new { recipientName = "Quality", recipientEmail = "quality@customer.example.test", validDays = 7 });
        Assert.True(link.Status == HttpStatusCode.Created, $"{link.Status} {link.Body}");
        var openings = $"result-links/{link.Body.GetProperty("link").GetProperty("id").GetGuid()}/openings";
        Assert.Equal(HttpStatusCode.OK, (await Planner.Client.GetAsync(openings)).Status);

        await LimitAsync(Planner.Member, "calibration");

        Assert.Equal(NotFound, (await Planner.Client.GetAsync($"inspections/{inspection}")).Refusal);
        Assert.Equal(NotFound, (await Planner.Client.GetAsync($"inspections/{inspection}/result")).Refusal);
        Assert.Equal(NotFound, (await Planner.Client.GetAsync($"inspections/{inspection}/result-links")).Refusal);
        Assert.Equal(NotFound, (await Planner.Client.GetAsync(openings)).Refusal);
        Assert.Empty(ItemsOf(await Planner.Client.ReadAsync("inspections")));
        Assert.Equal(NotFound, (await Planner.Client.GetAsync($"{Findings}/{finding}")).Refusal);
        Assert.Empty(ItemsOf(await Planner.Client.ReadAsync(Findings)));

        // A person keeps their duty. The name of the hidden work stays out of it.
        await AssignFindingAsync(finding, Planner.Member);
        var duty = await Planner.Client.ReadAsync($"{Findings}/{finding}");
        Assert.DoesNotContain(Hidden, duty.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NobodyGetsOrMakesWorkOutsideTheLimit()
    {
        var work = await CreateWorkAsync();
        var team = await CreateTeamAsync(Technician.Member);
        await LimitAsync(Technician.Member, "calibration");
        await LimitAsync(Planner.Member, "calibration");

        var all = $"work-orders/assignees?facilityId={Organization.FacilityId}";
        Assert.Contains(ItemsOf(await Admin.ReadAsync(all)), row => IdOf(row) == Technician.Member);
        Assert.DoesNotContain(
            ItemsOf(await Admin.ReadAsync($"{all}&workTypeId={WorkType}")), row => IdOf(row) == Technician.Member);
        var given = await Admin.PutAsync($"work-orders/{work}/assignment", new { version = 1, assigneeId = Technician.Member });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, given.Status);

        // The queue of the team shows it to the others, but not to this person.
        await AssignAsync(work, assignee: null, team);
        Assert.Empty(ItemsOf(await Technician.Client.ReadAsync("work-orders")));
        Assert.Equal(NotFound, (await Technician.Client.PostAsync($"work-orders/{work}/claim", new { version = 2 })).Refusal);

        Assert.Equal(NotAllowed, (await Planner.Client.PostAsync("work-orders", Body(WorkType, "New"))).Refusal);
        var own = await Planner.Client.PostAsync("work-orders", Body(await TypeAsync("calibration"), "Own"));
        Assert.Equal(HttpStatusCode.Created, own.Status);
        var moved = await Planner.Client.PutAsync($"work-orders/{own.Id}", new
        {
            version = own.Version,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Own",
            description = "What has to be done.",
        });
        Assert.Equal(NotAllowed, moved.Refusal);
    }

    /// <summary>The button makes corrective work, so it is for people who may see such work.</summary>
    [Fact]
    public async Task NobodyMakesCorrectiveWorkOutsideTheLimit()
    {
        var finding = await WrittenAsync();
        await LimitAsync(Planner.Member, "calibration");

        var refused = await CreateOrderAsync(Planner.Client, finding);
        Assert.Equal(NotAllowed, refused.Refusal);
        Assert.Null(OrderOf(await Admin.GetAsync($"{Findings}/{finding}")));

        await LimitAsync(Planner.Member, "calibration", "corrective");
        Assert.NotNull(OrderOf(Done(await CreateOrderAsync(Planner.Client, finding))));
    }

    /// <summary>Otherwise the person could neither open the work nor stop the timer.</summary>
    [Fact]
    public async Task WorkKeepsATypeThatItsPersonMaySee()
    {
        var work = await CreateWorkAsync(Technician.Member);
        await ActAsync(Technician.Client, work, "start");
        await LimitAsync(Technician.Member, "corrective", "calibration");

        var refused = await ChangeTypeAsync(work, "safety_incident");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), refused.Refusal);
        Assert.Equal(["assigneeId"], refused.Fields);
        Assert.Equal(1L, await RunningAsync(work));
        Assert.Equal(HttpStatusCode.OK, (await Technician.Client.GetAsync($"work-orders/{work}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await ChangeTypeAsync(work, "calibration")).Status);

        // Nobody has this work, so nobody loses it.
        Assert.Equal(HttpStatusCode.OK, (await ChangeTypeAsync(await CreateWorkAsync(), "safety_incident")).Status);
    }

    /// <summary>The rule holds for administrators too, so only another administrator narrows or lifts their limit.</summary>
    [Fact]
    public async Task NobodyChangesTheirOwnLimit()
    {
        var own = IdOf(Assert.Single(ItemsOf(await Admin.ReadAsync(Grants)), row => row.GetProperty("isOwn").GetBoolean()));
        await Organization.ExecuteAsync(
            "INSERT INTO org.work_type_grants (tenant_id, membership_id, work_type_id, created_at) VALUES ($1, $2, $3, now())",
            Organization.Id, own, await TypeAsync("inspection"));
        var version = await MemberVersionAsync(own);

        foreach (var types in new[] { null, new[] { await TypeAsync("calibration") } })
        {
            Assert.Equal(
                (HttpStatusCode.Forbidden, "work_type_grant.own_limit"),
                (await Admin.PutAsync($"{Grants}/{own}", new { version, workTypeIds = types })).Refusal);
        }

        Assert.Equal(version, await MemberVersionAsync(own));
        var row = Assert.Single(ItemsOf(await Admin.ReadAsync($"{Grants}?limited=true")));
        Assert.Equal("inspection", TextOf(Assert.Single(row.GetProperty("workTypes").EnumerateArray()), "key"));

        var second = await SignInAsync("second", Role.OrgAdmin);
        Assert.Equal(
            HttpStatusCode.OK,
            (await second.Client.PutAsync($"{Grants}/{own}", new { version, workTypeIds = (Guid[]?)null })).Status);
    }

    [Fact]
    public async Task ATimerOnHiddenWorkStops()
    {
        var work = await CreateWorkAsync(Technician.Member);
        await ActAsync(Technician.Client, work, "start");
        Assert.Equal(1L, await RunningAsync(work));

        await LimitAsync(Technician.Member, "calibration");

        Assert.Equal(0L, await RunningAsync(work));
        Assert.Equal(NotFound, (await Technician.Client.GetAsync($"work-orders/{work}")).Refusal);
    }

    [Fact]
    public async Task OnlyAnAdministratorOfTheOrganizationSetsLimits()
    {
        var type = await TypeAsync("calibration");
        var version = await MemberVersionAsync(Technician.Member);
        var path = $"{Grants}/{Technician.Member}";
        foreach (var person in new[] { Planner.Client, Technician.Client })
        {
            Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await person.GetAsync(Grants)).Refusal);
            Assert.Equal(
                (HttpStatusCode.Forbidden, "auth.forbidden"),
                (await person.PutAsync(path, new { version, workTypeIds = new[] { type } })).Refusal);
        }

        var empty = await Admin.PutAsync(path, new { version, workTypeIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.BadRequest, empty.Status);
        Assert.Equal(["workTypeIds"], empty.Fields);
        var unknown = await Admin.PutAsync(path, new { version, workTypeIds = new[] { Guid.NewGuid() } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.Status);
        Assert.Equal(
            NotFound, (await Admin.PutAsync($"{Grants}/{Guid.NewGuid()}", new { version, workTypeIds = new[] { type } })).Refusal);

        await LimitAsync(Technician.Member, "calibration");
        var stale = await Admin.PutAsync(path, new { version, workTypeIds = new[] { type } });
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);

        var limited = Assert.Single(ItemsOf(await Admin.ReadAsync($"{Grants}?limited=true")));
        Assert.Equal(Technician.Member, IdOf(limited));
        Assert.Equal("calibration", TextOf(Assert.Single(limited.GetProperty("workTypes").EnumerateArray()), "key"));
        Assert.Equal(2, ItemsOf(await Admin.ReadAsync($"{Grants}?pageSize=2")).Count);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 AND action = 'member.work_types_changed'",
            Technician.Member));
    }

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    private static async Task<string> ExportAsync(OrganizationClient person) =>
        Encoding.UTF8.GetString(await person.ReadBytesAsync("reports/work-orders/export?format=Csv"));

    /// <summary>The same figure from the list, the counters, the report, the start page and the export.</summary>
    private static async Task<(int List, int Card, int Report, int Page, int Export)> CountAsync(OrganizationClient person)
    {
        var page = await person.ReadAsync("dashboard");
        var lines = (await ExportAsync(person)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return (
            (await person.ReadAsync("work-orders")).GetProperty("total").GetInt32(),
            (await person.ReadAsync("work-orders/summary")).GetProperty("open").GetInt32(),
            (await person.ReadAsync("reports/work-orders")).GetProperty("totals").GetProperty("total").GetInt32(),
            page.GetProperty("summary").GetProperty("open").GetInt32(),
            lines.Length - 1);
    }

    private object Body(Guid workTypeId, string title) => new
    {
        facilityId = Organization.FacilityId,
        workTypeId,
        priority = "Medium",
        title,
        description = "What has to be done.",
        assignment = new { },
    };

    private async Task<Guid> CreateOfTypeAsync(string key, string title)
    {
        var created = await Admin.PostAsync("work-orders", Body(await TypeAsync(key), title));
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<Answer> ChangeTypeAsync(Guid work, string key) => await Admin.PutAsync($"work-orders/{work}", new
    {
        version = (await Admin.ReadAsync($"work-orders/{work}")).GetProperty("version").GetInt32(),
        workTypeId = await TypeAsync(key),
        priority = "Medium",
        title = "Pump",
        description = "What has to be done.",
    });

    private async Task<Guid> AttachAsync(Guid work)
    {
        using var body = new ByteArrayContent(TestImages.Pdf)
        {
            Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") },
        };
        var file = await Admin.PostAsync($"work-orders/{work}/files?name=Plan.pdf", body);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        return file.Id;
    }

    private async Task<Guid> TypeAsync(string key) => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = $2", Organization.Id, key))!;

    private async Task<int> MemberVersionAsync(Guid member) => (int)(await Organization.ExecuteAsync(
        "SELECT version FROM identity.memberships WHERE id = $1", member))!;

    private async Task<long> RunningAsync(Guid work) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.time_entries WHERE work_order_id = $1 AND ended_at IS NULL", work))!;

    /// <summary>Without a type the limit goes away.</summary>
    private async Task LimitAsync(Guid member, params string[] keys)
    {
        var types = new List<Guid>();
        foreach (var key in keys)
        {
            types.Add(await TypeAsync(key));
        }

        var saved = await Admin.PutAsync($"{Grants}/{member}", new
        {
            version = await MemberVersionAsync(member),
            workTypeIds = keys.Length == 0 ? null : types,
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"limit: {saved.Status} {saved.Body}");
    }
}
