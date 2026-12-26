using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What happens to unfinished work when other people than before handle its category.</summary>
public sealed class SensitiveHandoverTests(DatabaseFixture database) : CatalogTestBase(database)
{
    private const string Turn = "UPDATE org.request_categories SET is_sensitive = true WHERE id = $1";
    private static readonly (HttpStatusCode, string) WithoutTeam =
        (HttpStatusCode.Conflict, "request_category.site_without_team");

    private Person handler = null!;
    private Person technician = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        handler = await SignInAsync("handler", Role.Planner);
        technician = await SignInAsync("technician", Role.Technician);
    }

    [Fact]
    public async Task ACategoryThatBecomesSensitiveTakesTheWorkFromOthers()
    {
        var work = await StartedWorkAsync(technician);

        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(Category, await CreateTeamAsync(handler.Member))).Status);

        await AssertTakenOffAsync(work);
    }

    [Fact]
    public async Task ATeamThatNoLongerHandlesTheCategoryLosesItsWork()
    {
        var staying = await CreateTeamAsync(handler.Member);
        var leaving = await CreateTeamAsync(technician.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, staying, leaving)).Status);
        var work = await StartedWorkAsync(technician, leaving);

        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, staying)).Status);

        await AssertTakenOffAsync(work);
        Assert.Null(await ColumnAsync("team_id", work));
    }

    [Fact]
    public async Task WhoLeavesTheTeamLosesTheWorkAndTheTimer()
    {
        var team = await CreateTeamAsync(handler.Member, technician.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, team)).Status);
        var work = await StartedWorkAsync(technician, team);

        await SetTeamAsync(team, handler.Member);

        await AssertTakenOffAsync(work);
        Assert.Equal(team, await ColumnAsync("team_id", work));
    }

    [Fact]
    public async Task WhoStaysInTheTeamKeepsTheWorkAndTheTimer()
    {
        var other = await SignInAsync("other", Role.Technician);
        var team = await CreateTeamAsync(handler.Member, technician.Member, other.Member);
        var work = await StartedWorkAsync(technician, team);

        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, team)).Status);
        await SetTeamAsync(team, handler.Member, technician.Member);

        Assert.Equal(technician.Member, await ColumnAsync("assignee_id", work));
        Assert.Equal("InProgress", await ColumnAsync("status", work));
        Assert.Equal(1L, await RunningTimersAsync(work));
    }

    [Fact]
    public async Task AQueueOutsideTheTeamsIsEmptied()
    {
        var foreign = await CreateTeamAsync(technician.Member);
        var work = await CreateInCategoryAsync(null, foreign);

        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(Category, await CreateTeamAsync(handler.Member))).Status);

        Assert.Null(await ColumnAsync("team_id", work));
        var last = (await handler.Client.ReadAsync($"work-orders/{work}/history")).GetProperty("items")[0];
        Assert.Equal("work_order.assigned", TextOf(last, "action"));
    }

    [Fact]
    public async Task WorkThatWaitedForItsReviewGoesBackToNobody()
    {
        var work = await StartedWorkAsync(technician);
        await ActAsync(technician.Client, work, "submit", version => new { version, solution = "Done." });
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(Category, await CreateTeamAsync(handler.Member))).Status);
        Assert.Equal("PendingReview", await ColumnAsync("status", work));
        Assert.Null(await ColumnAsync("assignee_id", work));

        await ActAsync(handler.Client, work, "return", version => new { version, reason = "Still dark." });

        Assert.Equal("Open", await ColumnAsync("status", work));
    }

    [Fact]
    public async Task ACategoryWithWaitingWorkNeedsATeamWithAMember()
    {
        var request = await AskAsync(Requester.Client, null, null);
        Assert.Equal(HttpStatusCode.Created, request.Status);
        var empty = await CreateTeamAsync();

        Assert.Equal(WithoutTeam, (await MakeSensitiveAsync(Category, empty)).Refusal);
        Assert.Equal(false, await Organization.ExecuteAsync(
            "SELECT is_sensitive FROM org.request_categories WHERE id = $1", Category));

        await SetTeamAsync(empty, handler.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, empty)).Status);
        Assert.Equal(WithoutTeam, (await MakeSensitiveAsync(Category, await CreateTeamAsync())).Refusal);
    }

    [Fact]
    public async Task TheLastTeamStaysWhileWorkWaits()
    {
        var team = await CreateTeamAsync(handler.Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, team)).Status);
        var request = await AskAsync(Requester.Client, null, null);
        Assert.Equal(HttpStatusCode.Created, request.Status);

        Assert.Equal(WithoutTeam, (await EmptyAsync(team)).Refusal);
        Assert.Equal(WithoutTeam, (await SwitchOffAsync(team)).Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.teams t JOIN org.team_members m ON m.team_id = t.id WHERE t.id = $1 AND t.is_active",
            team));

        // Nothing waits any more, so nobody is needed.
        await ActAsync(handler.Client, request.Id, "reject", version => new { version, reason = "Not ours." });
        Assert.Equal(HttpStatusCode.OK, (await SwitchOffAsync(team)).Status);
        Assert.Equal(HttpStatusCode.OK, (await EmptyAsync(team)).Status);
    }

    [Theory]
    [InlineData("request")]
    [InlineData("work")]
    [InlineData("change")]
    public async Task WorkThatIsWrittenWhileTheCategoryClosesIsRefused(string kind)
    {
        var present = await CreateWorkAsync();
        await using var held = await HeldOrganization.HoldRecordAsync(Database, Organization, Turn, Category);

        var writing = kind switch
        {
            "request" => AskAsync(Requester.Client, null, null),
            "work" => PostWorkAsync(null, null),
            _ => Admin.PutAsync($"work-orders/{present}", new
            {
                version = 1,
                categoryId = Category,
                workTypeId = WorkType,
                priority = "Medium",
                title = "Pump leaks",
                description = "Water below the pump.",
            }),
        };
        await held.CommitWhenBlockedAsync();

        Assert.Equal(WrongTarget, (await writing).Refusal);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.work_orders WHERE category_id = $1", Category));
    }

    [Fact]
    public async Task ACategoryThatClosesWaitsForTheWorkThatIsWritten()
    {
        var work = await CreateWorkAsync(technician.Member);
        await ActAsync(technician.Client, work, "start");
        var team = await CreateTeamAsync(handler.Member);
        await using var held = await HeldOrganization.HoldRecordAsync(
            Database, Organization,
            """
            WITH held AS MATERIALIZED (SELECT id FROM org.request_categories WHERE id = $2 FOR SHARE)
            UPDATE org.work_orders w SET category_id = held.id FROM held WHERE w.id = $1
            """, work, Category);

        var closing = MakeSensitiveAsync(Category, team);
        await held.CommitWhenBlockedAsync();

        Assert.Equal(HttpStatusCode.OK, (await closing).Status);
        await AssertTakenOffAsync(work);
    }

    /// <summary>The work waits for somebody, its history says who had it, and that person can start other work.</summary>
    private async Task AssertTakenOffAsync(Guid work)
    {
        Assert.Null(await ColumnAsync("assignee_id", work));
        Assert.Equal("Open", await ColumnAsync("status", work));
        Assert.Equal(0L, await RunningTimersAsync(work));
        Assert.Equal(NotFound, (await technician.Client.GetAsync($"work-orders/{work}")).Refusal);

        var last = (await handler.Client.ReadAsync($"work-orders/{work}/history")).GetProperty("items")[0];
        Assert.Equal("work_order.assigned", TextOf(last, "action"));
        Assert.NotNull(TextOf(last, "fromName"));
        Assert.Null(TextOf(last, "toName"));

        await ActAsync(technician.Client, await CreateWorkAsync(technician.Member), "start");
    }

    private async Task<Guid> StartedWorkAsync(Person person, Guid? team = null)
    {
        var work = await CreateInCategoryAsync(person.Member, team);
        await ActAsync(person.Client, work, "start");
        return work;
    }

    private async Task<Guid> CreateInCategoryAsync(Guid? assignee, Guid? team)
    {
        var created = await PostWorkAsync(assignee, team);
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Id;
    }

    private Task<Answer> PostWorkAsync(Guid? assignee, Guid? team) => handler.Client.PostAsync("work-orders", new
    {
        facilityId = Organization.FacilityId,
        categoryId = Category,
        workTypeId = WorkType,
        priority = "Medium",
        title = "Terminal is dark",
        description = "At the first till.",
        assignment = new { assigneeId = assignee, teamId = team },
    });

    private async Task<Answer> EmptyAsync(Guid team) => await Admin.PutAsync(
        $"teams/{team}/members", new { version = await TeamVersionAsync(team), memberIds = Array.Empty<Guid>() });

    private async Task<Answer> SwitchOffAsync(Guid team) =>
        await Admin.PostAsync($"teams/{team}/deactivate", new { version = await TeamVersionAsync(team) });

    private Task<object?> TeamVersionAsync(Guid team) =>
        Organization.ExecuteAsync("SELECT version FROM org.teams WHERE id = $1", team);

    private Task<object?> RunningTimersAsync(Guid work) => Organization.ExecuteAsync(
        "SELECT count(*) FROM org.time_entries WHERE work_order_id = $1 AND ended_at IS NULL", work);

    private async Task<object?> ColumnAsync(string column, Guid work) =>
        await Organization.ExecuteAsync($"SELECT {column} FROM org.work_orders WHERE id = $1", work) is { } value
            and not DBNull ? value : null;
}
