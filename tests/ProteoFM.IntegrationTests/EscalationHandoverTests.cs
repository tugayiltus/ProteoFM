using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A level that tells people first and then gives the work to somebody else. Runs alone, like each sweep.</summary>
[Collection(nameof(RunsAlone))]
public sealed class EscalationHandoverTests(DatabaseFixture database) : SlaTestBase(database)
{
    private const string Rules = "escalation-rule-sets";

    private static readonly string[] Planner = ["Planner"];

    [Fact]
    public async Task TheFirstLevelTellsAndTheSecondHandsOverOnce()
    {
        await PublishAsync();
        var team = await CreateTeamAsync();
        await PromiseAsync(null, new { teamId = team });
        var id = await CreateAsync(Member);
        await MoveAsync(Technician, id, "start", version => new { version });
        var start = Now;

        // The target is four hours. The levels come after two and four of them.
        await AtAsync(start.AddMinutes(121));
        Assert.Equal(1L, await LevelsAsync(id));
        Assert.Equal("InProgress", (await ReadAsync(id)).GetProperty("status").GetString());
        var before = await VersionAsync(id);

        Api.Clock.Advance(start.AddMinutes(241) - Now);
        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();

        Assert.Equal(2L, await LevelsAsync(id));
        Assert.Equal(before + 1, await VersionAsync(id));
        Assert.Equal((team, null), await HolderAsync(id));
        Assert.Equal("Open", (await ReadAsync(id)).GetProperty("status").GetString());
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.time_entries WHERE work_order_id = $1 AND ended_at IS NULL", id));
    }

    [Fact]
    public async Task APersonGetsTheWorkAndHearsOfIt()
    {
        await PublishAsync();
        var second = await SecondAsync();
        await PromiseAsync(new { assigneeId = second });
        var id = await CreateAsync(Member);

        await AtAsync(Now.AddMinutes(121));

        Assert.Equal((null, second), await HolderAsync(id));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            """
            SELECT count(*) FROM org.notifications AS notices JOIN identity.memberships AS members
            ON members.user_id = notices.user_id AND members.tenant_id = notices.tenant_id
            WHERE members.id = $1 AND notices.kind = 'Assigned'
            """, second));
    }

    /// <summary>The rule was right when it was written. The right is read again when the level comes.</summary>
    [Fact]
    public async Task ATargetWithoutTheRightDoesNotGetTheWork()
    {
        await PublishAsync();
        var second = await SecondAsync();
        await PromiseAsync(new { assigneeId = second });
        var id = await CreateAsync(Member);
        var other = await Organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'calibration'", Organization.Id);
        var version = await Organization.ExecuteAsync("SELECT version FROM identity.memberships WHERE id = $1", second);
        var limited = await Admin.PutAsync($"work-type-grants/{second}", new { version, workTypeIds = new[] { other } });
        Assert.Equal(HttpStatusCode.OK, limited.Status);

        await AtAsync(Now.AddMinutes(121));

        Assert.Equal(1L, await LevelsAsync(id));
        Assert.Equal((null, Member), await HolderAsync(id));
    }

    [Fact]
    public async Task WorkThatWasHandedInStaysWhereItIs()
    {
        await PublishAsync();
        await PromiseAsync(new { teamId = await CreateTeamAsync() });
        var id = await CreateAsync(Member);
        await DeliverAsync(id);

        await AtAsync(Now.AddMinutes(121));

        Assert.Equal(0L, await LevelsAsync(id));
        Assert.Equal((null, Member), await HolderAsync(id));
    }

    [Fact]
    public async Task ATargetIsOneTeamOrPersonOfTheOrganization()
    {
        var unknown = await Admin.PostAsync(Rules, RuleSet(new { teamId = Guid.NewGuid() }));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), Of(unknown));
        var both = await Admin.PostAsync(Rules, RuleSet(new { teamId = await CreateTeamAsync(), assigneeId = Member }));
        Assert.Equal(HttpStatusCode.BadRequest, both.Status);
        var none = await Admin.PostAsync(Rules, RuleSet(new { }));
        Assert.Equal(HttpStatusCode.BadRequest, none.Status);
    }

    /// <summary>One level for each target, after two hours, four hours and so on.</summary>
    private static object RuleSet(params object?[] targets) => new
    {
        levels = targets.Select((handover, index) => new { percent = 50 * (index + 1), recipients = Planner, handover }),
    };

    private async Task PromiseAsync(params object?[] targets) =>
        Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsync(Rules, RuleSet(targets))).Status);

    private async Task<Guid> CreateTeamAsync()
    {
        var team = await Admin.PostAsync("teams", new { facilityId = Organization.FacilityId, name = "Night" });
        Assert.Equal(HttpStatusCode.Created, team.Status);
        return team.Id;
    }

    private async Task<Guid> SecondAsync()
    {
        var email = $"second@{Organization.Slug}.test";
        await Organization.AddMemberAsync(email, Role.Technician);
        return await Admin.MemberAsync(email);
    }

    private async Task AtAsync(DateTimeOffset moment)
    {
        Api.Clock.Advance(moment - Now);
        await SweepAsync();
    }

    private async Task<int> VersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", id))!;

    private async Task<(Guid? Team, Guid? Person)> HolderAsync(Guid id) => (
        await Organization.ExecuteAsync("SELECT team_id FROM org.work_orders WHERE id = $1", id) as Guid?,
        await Organization.ExecuteAsync("SELECT assignee_id FROM org.work_orders WHERE id = $1", id) as Guid?);

    private async Task<long> LevelsAsync(Guid id) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.escalations WHERE work_order_id = $1", id))!;
}
