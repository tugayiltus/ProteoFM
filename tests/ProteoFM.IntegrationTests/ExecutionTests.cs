using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ExecutionTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");
    private static readonly (HttpStatusCode, string) TimerRuns = (HttpStatusCode.Conflict, "work_order.timer_running");
    private static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private Guid workType;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task OnlyTheAssigneeMakesWorkViewedAndOnlyOnPurpose()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var (other, _) = await SignInAsync("other", Role.Technician);
        var id = await CreateAsync("Pump", member);

        Assert.Equal("Assigned", (await person.ReadAsync($"work-orders/{id}")).GetProperty("status").GetString());
        Assert.Equal(Forbidden, (await ActAsync(admin, id, "view")).Refusal);
        Assert.Equal(NotFound, (await ActAsync(other, id, "view")).Refusal);
        Assert.Equal("Viewed", StatusOf(await ActAsync(person, id, "view")));
    }

    [Fact]
    public async Task TheTimerRunsFromStartToHoldAndAgainFromResume()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var id = await CreateAsync("Pump", member);

        Assert.Equal("InProgress", StatusOf(await ActAsync(person, id, "start")));
        api.Clock.Advance(TimeSpan.FromMinutes(25));
        Assert.Equal(HttpStatusCode.BadRequest, (await ActAsync(person, id, "hold")).Status);
        Assert.Equal(1, await RunningAsync());
        Assert.Equal("OnHold", StatusOf(await HoldAsync(person, id)));
        Assert.Equal(0, await RunningAsync());
        Assert.Equal("InProgress", StatusOf(await ActAsync(person, id, "resume")));
        Assert.Equal(1, await RunningAsync());

        var times = (await person.ReadAsync($"work-orders/{id}/time-entries")).GetProperty("items");
        Assert.Equal([null, 25], times.EnumerateArray().Select(MinutesOf));
        Assert.All(times.EnumerateArray(), time => Assert.Equal("Timer", time.GetProperty("kind").GetString()));
    }

    [Fact]
    public async Task OnePersonHasOneTimerAlsoWithTwoDevices()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var (first, second) = (await CreateAsync("Pump", member), await CreateAsync("Fan", member));

        var answers = await Task.WhenAll(ActAsync(person, first, "start"), ActAsync(person, second, "start"));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(TimerRuns, Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Equal(1, await RunningAsync());
    }

    [Theory]
    [InlineData("assignment")]
    [InlineData("cancel")]
    public async Task ReassigningAndCancellingStopTheTimer(string way)
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var (_, next) = await SignInAsync("next", Role.Technician);
        var id = await CreateAsync("Pump", member);
        var version = (await ActAsync(person, id, "start")).Version;

        var done = way == "cancel"
            ? await admin.PostAsync($"work-orders/{id}/cancel", new { version, reason = "Not needed." })
            : await admin.PutAsync($"work-orders/{id}/assignment", new { version, assigneeId = next });

        Assert.Equal(HttpStatusCode.OK, done.Status);
        Assert.Equal(0, await RunningAsync());
    }

    [Theory]
    [InlineData("roles")]
    [InlineData("deactivate")]
    public async Task WhoeverLosesTheRoleOrTheAccessCollectsNoMoreTime(string way)
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var id = await CreateAsync("Pump", member);
        await ActAsync(person, id, "start");
        var version = (int)(await organization.ExecuteAsync(
            "SELECT version FROM identity.memberships WHERE id = $1", member))!;
        var requester = new { role = "Requester", facilityId = organization.FacilityId };

        var done = way == "roles"
            ? await admin.PutAsync($"members/{member}/roles", new { version, grants = new[] { requester } })
            : await admin.PostAsync($"members/{member}/deactivate", new { version });

        Assert.Equal(HttpStatusCode.OK, done.Status);
        Assert.Equal(0, await RunningAsync());
    }

    /// <summary>Starting waits for the work order, and the role is taken away meanwhile.</summary>
    [Fact]
    public async Task LosingTheRoleWhileWorkStartsLeavesNoTimerRunning()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var id = await CreateAsync("Pump", member);
        var version = (int)(await organization.ExecuteAsync(
            "SELECT version FROM identity.memberships WHERE id = $1", member))!;
        await using var blocker = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand("SELECT 1 FROM org.work_orders WHERE id = $1 FOR UPDATE", blocker);
        hold.Parameters.AddWithValue(id);
        await hold.ExecuteNonQueryAsync(Token);

        var start = ActAsync(person, id, "start");
        await WaitForBlockedAsync(blocker);
        var requester = new { role = "Requester", facilityId = organization.FacilityId };
        var change = admin.PutAsync($"members/{member}/roles", new { version, grants = new[] { requester } });
        await Task.WhenAny(change, Task.Delay(TimeSpan.FromSeconds(1), Token));
        await transaction.CommitAsync(Token);
        await start;

        Assert.Equal(HttpStatusCode.OK, (await change).Status);
        Assert.Equal(0, await RunningAsync());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public async Task TimeEnteredByHandIsPositiveAndAtMostOneDay(int minutes, bool isAccepted)
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var id = await CreateAsync("Pump", member);
        await ActAsync(person, id, "start");
        var end = api.Clock.GetUtcNow();

        var added = await AddTimeAsync(person, id, end.AddMinutes(-minutes), end);

        Assert.Equal(isAccepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest, added.Status);
    }

    [Fact]
    public async Task TimeIsOnlyForTheAssigneeAndNeverInTheFuture()
    {
        var (person, member) = await SignInAsync("tech", Role.Technician);
        var id = await CreateAsync("Pump", member);
        var now = api.Clock.GetUtcNow();

        Assert.Equal(WrongStatus, (await AddTimeAsync(person, id, now.AddMinutes(-5), now)).Refusal);
        await ActAsync(person, id, "start");
        Assert.Equal(Forbidden, (await AddTimeAsync(admin, id, now.AddMinutes(-5), now)).Refusal);
        Assert.Equal(
            HttpStatusCode.BadRequest, (await AddTimeAsync(person, id, now, now.AddMinutes(5))).Status);
    }

    private static string? StatusOf(Answer answer) => answer.Body.GetProperty("status").GetString();

    private static int? MinutesOf(JsonElement time) =>
        time.GetProperty("minutes") is { ValueKind: JsonValueKind.Number } minutes ? minutes.GetInt32() : null;

    /// <summary>Acts on the version that is stored now.</summary>
    private async Task<Answer> ActAsync(OrganizationClient person, Guid id, string action) =>
        await person.PostAsync($"work-orders/{id}/{action}", new { version = await VersionAsync(id) });

    private async Task<Answer> HoldAsync(OrganizationClient person, Guid id) => await person.PostAsync(
        $"work-orders/{id}/hold", new { version = await VersionAsync(id), reason = "Parts", note = "Seal is missing." });

    private static Task<Answer> AddTimeAsync(
        OrganizationClient person, Guid id, DateTimeOffset startedAt, DateTimeOffset endedAt) =>
        person.PostAsync($"work-orders/{id}/time-entries", new { startedAt, endedAt, note = "Forgot the timer." });

    private async Task<int> VersionAsync(Guid id) => (int)(await organization.ExecuteAsync(
        "SELECT version FROM org.work_orders WHERE id = $1", id))!;

    private static async Task WaitForBlockedAsync(NpgsqlConnection blocker)
    {
        await using var count = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE pg_backend_pid() = ANY(pg_blocking_pids(pid))", blocker);
        // Inside a transaction the list of connections stays as it was first read, so a later connection would be missing.
        await using var forget = new NpgsqlCommand("SELECT pg_stat_clear_snapshot()", blocker);
        while ((long)(await count.ExecuteScalarAsync(Token))! == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
            await forget.ExecuteNonQueryAsync(Token);
        }
    }

    private async Task<int> RunningAsync() => (int)(await organization.ExecuteAsync(
        "SELECT count(*)::int FROM org.time_entries WHERE tenant_id = $1 AND ended_at IS NULL", organization.Id))!;

    private async Task<Guid> CreateAsync(string title, Guid assignee)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = organization.FacilityId,
            workTypeId = workType,
            priority = "Medium",
            title,
            description = "What has to be done.",
            assignment = new { assigneeId = assignee },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<(OrganizationClient Client, Guid Member)> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return (
            new OrganizationClient(await api.SignInAsync(organization, email), organization),
            await admin.MemberAsync(email));
    }
}
