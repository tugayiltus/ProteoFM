using System.Net;
using System.Text.Json;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Work for another team that belongs to a main work.</summary>
public sealed class DependentWorkTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private static readonly (HttpStatusCode, string) Outdated = (HttpStatusCode.Conflict, "version.conflict");

    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private Person Electrician { get; set; } = null!;

    private Person Mechanic { get; set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Electrician = await SignInAsync("electric", Role.Technician);
        Mechanic = await SignInAsync("mechanic", Role.Technician);
    }

    [Fact]
    public async Task AnotherTeamGetsItsOwnWork()
    {
        var main = await StartedAsync();
        var team = await CreateTeamAsync(Mechanic.Member);
        var dueAt = Api.Clock.GetUtcNow().AddDays(2);

        var opened = await OpenAsync(Electrician.Client, main, team, Mechanic.Member, dueAt: dueAt);

        Assert.True(opened.Status == HttpStatusCode.Created, $"dependent: {opened.Status} {opened.Body}");
        var link = Assert.Single(DependentsOf(await Admin.ReadAsync($"work-orders/{main}/dependents")));
        Assert.Equal("Assigned", TextOf(link, "status"));
        var details = link.GetProperty("details");
        Assert.Equal("The bearing is worn.", TextOf(details, "diagnosis"));
        Assert.Equal("Not electrical.", TextOf(details, "reason"));
        Assert.Equal(dueAt.ToUnixTimeSeconds(), details.GetProperty("dueAt").GetDateTimeOffset().ToUnixTimeSeconds());
        var made = details.GetProperty("workOrderId").GetGuid();
        var own = await Mechanic.Client.ReadAsync($"work-orders/{made}");
        Assert.Equal("The bearing is worn.", TextOf(own, "description"));
        Assert.Equal(team, own.GetProperty("team").GetProperty("id").GetGuid());
        Assert.Equal(
            main,
            (await Admin.ReadAsync($"work-orders/{made}/dependents")).GetProperty("main").GetProperty("details")
                .GetProperty("workOrderId").GetGuid());
    }

    [Fact]
    public async Task WorkThatThePersonMayNotOpenShowsOnlyItsNumberStateAndTeam()
    {
        var main = await StartedAsync();
        var team = await CreateTeamAsync(Mechanic.Member);
        var opened = await OpenAsync(Electrician.Client, main, team, Mechanic.Member);
        Assert.True(opened.Status == HttpStatusCode.Created, $"dependent: {opened.Status} {opened.Body}");
        var full = Assert.Single(DependentsOf(await Admin.ReadAsync($"work-orders/{main}/dependents")));
        var made = full.GetProperty("details").GetProperty("workOrderId").GetGuid();

        var below = await Electrician.Client.ReadAsync($"work-orders/{main}/dependents");
        var above = await Mechanic.Client.ReadAsync($"work-orders/{made}/dependents");

        Assert.Equal(NotFound, (await Electrician.Client.GetAsync($"work-orders/{made}")).Refusal);
        Assert.Equal(NotFound, (await Mechanic.Client.GetAsync($"work-orders/{main}")).Refusal);
        var hidden = Assert.Single(DependentsOf(below));
        Assert.Equal(TextOf(full, "number"), TextOf(hidden, "number"));
        Assert.Equal("Assigned", TextOf(hidden, "status"));
        Assert.NotNull(TextOf(hidden, "teamName"));
        Assert.Equal("InProgress", TextOf(above.GetProperty("main"), "status"));
        Assert.All([hidden, above.GetProperty("main"), Assert.Single(DependentsOf(opened.Body))], work =>
        {
            Assert.Equal(JsonValueKind.Null, work.GetProperty("details").ValueKind);
            Assert.Equal(["number", "status", "teamName", "details"], work.EnumerateObject().Select(field => field.Name));
        });
    }

    [Fact]
    public async Task ATechnicianSeesTheTeamsThatCanGetTheWork()
    {
        var main = await StartedAsync();
        var team = await CreateTeamAsync(Mechanic.Member);
        var path = $"work-orders/{main}/dependents/teams";

        var teams = await Electrician.Client.ReadAsync(path);

        Assert.Equal(team, Assert.Single(teams.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(0, (await Electrician.Client.ReadAsync($"{path}?search=nothing-like-it")).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await Mechanic.Client.GetAsync(path)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Electrician.Client.GetAsync("teams")).Status);
    }

    [Fact]
    public async Task ADoubleClickMakesOne()
    {
        var main = await StartedAsync();
        var body = Body(await VersionOfAsync(main), null, Mechanic.Member);
        var path = $"work-orders/{main}/dependents";
        var key = Guid.NewGuid().ToString();

        var sent = await Task.WhenAll(
            Electrician.Client.PostAsync(path, body), Electrician.Client.PostAsync(path, body),
            Electrician.Client.PostAsync(path, body, key), Electrician.Client.PostAsync(path, body, key));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.Created);
        Assert.All(
            sent.Where(answer => answer.Status != HttpStatusCode.Created),
            answer => Assert.Equal(HttpStatusCode.Conflict, answer.Status));
        Assert.Single(DependentsOf(await Admin.ReadAsync(path)));
        Assert.Equal(2L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.work_orders WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task ACircleIsRefused()
    {
        var top = await CreateWorkAsync();
        var middle = await CreateWorkAsync();
        var bottom = await CreateWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await LinkAsync(top, middle)).Status);
        Assert.Equal(HttpStatusCode.OK, (await LinkAsync(middle, bottom)).Status);

        var own = await LinkAsync(top, top);
        var closed = await LinkAsync(bottom, top);

        Assert.Equal((HttpStatusCode.Conflict, "work_order.dependency_circle"), own.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "work_order.dependency_circle"), closed.Refusal);
    }

    [Fact]
    public async Task TwoLinksTogetherCloseNoCircle()
    {
        var first = await CreateWorkAsync();
        var second = await CreateWorkAsync();

        var sent = await Task.WhenAll(LinkAsync(first, second), LinkAsync(second, first));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.work_order_dependencies WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task WorkHasOneMainWork()
    {
        var first = await CreateWorkAsync();
        var second = await CreateWorkAsync();
        var shared = await CreateWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await LinkAsync(first, shared)).Status);

        Assert.Equal((HttpStatusCode.Conflict, "work_order.has_main"), (await LinkAsync(second, shared)).Refusal);
    }

    [Fact]
    public async Task NeededWorkComesFirst()
    {
        var main = await StartedAsync();
        await OpenAsync(Electrician.Client, main, null, Mechanic.Member);
        var needed = Assert.Single(DependentsOf(await Admin.ReadAsync($"work-orders/{main}/dependents")))
            .GetProperty("details").GetProperty("workOrderId").GetGuid();
        await OpenAsync(Electrician.Client, main, null, Mechanic.Member, isRequired: false);

        var early = await SubmitAsync(main);
        await ActAsync(Mechanic.Client, needed, "start");
        await ActAsync(Mechanic.Client, needed, "submit", version => new { version, solution = "New bearing." });
        var waiting = await SubmitAsync(main);
        await ActAsync(Admin, needed, "close");
        var delivered = await SubmitAsync(main);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.dependent_open"), early.Refusal);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.dependent_open"), waiting.Refusal);
        Assert.True(delivered.Status == HttpStatusCode.OK, $"submit: {delivered.Status} {delivered.Body}");
    }

    [Fact]
    public async Task OnlyWhoeverHasTheWorkOrPlansItAddsMore()
    {
        var main = await StartedAsync();
        var other = await CreateWorkAsync(Mechanic.Member);
        var version = await VersionOfAsync(main);

        var stranger = await OpenAsync(Mechanic.Client, main, null, Electrician.Member);
        var linked = await Electrician.Client.PostAsync(
            $"work-orders/{main}/dependents/link",
            new { version, workOrderId = other, diagnosis = "Worn.", reason = "Other team.", isRequired = true });
        var nobody = await OpenAsync(Electrician.Client, main, null, null);
        await OpenAsync(Electrician.Client, main, null, Mechanic.Member);
        var outdated = await Electrician.Client.PostAsync(
            $"work-orders/{main}/dependents", Body(version, null, Mechanic.Member));

        Assert.Equal(NotFound, stranger.Refusal);
        Assert.Equal(Forbidden, linked.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), nobody.Refusal);
        Assert.Equal(Outdated, outdated.Refusal);
    }

    /// <summary>The new work would be hidden from whoever opened it, or from whoever has to do it.</summary>
    [Fact]
    public async Task NobodyOpensWorkOfATypeOutsideTheLimit()
    {
        var calibration = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'calibration'", Organization.Id))!;
        var main = await StartedAsync();
        await LimitToAsync(Electrician.Member, "corrective");
        await LimitToAsync(Mechanic.Member, "corrective");
        var body = Body(await VersionOfAsync(main), null, Mechanic.Member);
        body["workTypeId"] = calibration;

        var refused = await Electrician.Client.PostAsync($"work-orders/{main}/dependents", body);
        var wrongPerson = await Admin.PostAsync($"work-orders/{main}/dependents", body);
        Assert.Empty(DependentsOf(await Admin.ReadAsync($"work-orders/{main}/dependents")));
        var opened = await OpenAsync(Electrician.Client, main, null, Mechanic.Member);

        Assert.Equal((HttpStatusCode.Forbidden, "work_type_grant.not_allowed"), refused.Refusal);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), wrongPerson.Refusal);
        Assert.Equal(HttpStatusCode.Created, opened.Status);
    }

    [Fact]
    public async Task DeliveredWorkTakesNoMore()
    {
        var main = await StartedAsync();
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(main)).Status);

        var late = await OpenAsync(Admin, main, null, Mechanic.Member);

        Assert.Equal((HttpStatusCode.Conflict, "work_order.wrong_status"), late.Refusal);
    }

    private static IReadOnlyList<JsonElement> DependentsOf(JsonElement links) =>
        [.. links.GetProperty("dependents").EnumerateArray()];

    private async Task<Guid> StartedAsync()
    {
        var main = await CreateWorkAsync(Electrician.Member);
        await ActAsync(Electrician.Client, main, "start");
        return main;
    }

    private Dictionary<string, object?> Body(
        int version, Guid? team, Guid? assignee, bool isRequired = true, DateTimeOffset? dueAt = null) => new()
        {
            ["version"] = version,
            ["title"] = "Change the bearing",
            ["workTypeId"] = WorkType,
            ["priority"] = "High",
            ["assignment"] = new { teamId = team, assigneeId = assignee },
            ["dueAt"] = dueAt,
            ["diagnosis"] = "The bearing is worn.",
            ["reason"] = "Not electrical.",
            ["isRequired"] = isRequired,
        };

    private async Task<Answer> OpenAsync(
        OrganizationClient person, Guid main, Guid? team, Guid? assignee, bool isRequired = true,
        DateTimeOffset? dueAt = null) =>
        await person.PostAsync(
            $"work-orders/{main}/dependents", Body(await VersionOfAsync(main), team, assignee, isRequired, dueAt));

    private async Task<Answer> LinkAsync(Guid main, Guid other) => await Admin.PostAsync(
        $"work-orders/{main}/dependents/link",
        new
        {
            version = await VersionOfAsync(main),
            workOrderId = other,
            diagnosis = "Worn.",
            reason = "Other team.",
            isRequired = true,
        });

    private async Task<Answer> SubmitAsync(Guid id) => await Electrician.Client.PostAsync(
        $"work-orders/{id}/submit", new { version = await VersionOfAsync(id), solution = "Works again." });

    private async Task<int> VersionOfAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", id))!;
}
